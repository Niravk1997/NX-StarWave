using Newtonsoft.Json;
using NodeNetwork_Math;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NodifyMath
{
    /// <summary>Saved NodifyMath layout (.nodify, JSON).</summary>
    public sealed class Layout_File
    {
        public int Version { get; set; } = 1;
        public List<Layout_Node> Nodes { get; set; } = new List<Layout_Node>();
        public List<Layout_Connection> Connections { get; set; } = new List<Layout_Connection>();
    }

    public sealed class Layout_Node
    {
        public int Id { get; set; }
        public string Type { get; set; }
        public string Title { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public bool Collapsed { get; set; }
        public string Background { get; set; }
        public string Foreground { get; set; }
        public Dictionary<string, string> State { get; set; } = new Dictionary<string, string>();
    }

    public sealed class Layout_Connection
    {
        public int From_Node { get; set; }
        public int From_Port { get; set; }
        public int To_Node { get; set; }
        public int To_Port { get; set; }
    }

    /// <summary>Saves and restores layouts, and imports NodeMath (.node) layouts.</summary>
    public static class Node_Layout
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        //---------------------------------------------------------------- save

        public static Layout_File Capture(Flow_Graph graph)
        {
            var file = new Layout_File();
            var ids = new Dictionary<Flow_Node, int>();
            foreach (var node in graph.Nodes)
            {
                int id = ids.Count + 1;
                ids[node] = id;
                var entry = new Layout_Node
                {
                    Id = id,
                    Type = node.Type_Key,
                    Title = node.Title,
                    X = node.X,
                    Y = node.Y,
                    Collapsed = node.Is_Collapsed,
                    Background = node.Background_Hex,
                    Foreground = node.Foreground_Hex,
                };
                node.Save_State(entry.State);
                file.Nodes.Add(entry);
            }
            foreach (var c in graph.Connections)
            {
                file.Connections.Add(new Layout_Connection
                {
                    From_Node = ids[c.Output.Node],
                    From_Port = c.Output.Index,
                    To_Node = ids[c.Input.Node],
                    To_Port = c.Input.Index,
                });
            }
            return file;
        }

        public static string To_Json(Flow_Graph graph) => JsonConvert.SerializeObject(Capture(graph), Formatting.Indented);

        //---------------------------------------------------------------- load

        /// <summary>Replaces the graph's contents with a saved layout. Returns warnings for parts that could not be restored.</summary>
        public static List<string> Restore(Flow_Graph graph, string json)
        {
            var file = JsonConvert.DeserializeObject<Layout_File>(json) ?? throw new FormatException("The layout file is empty.");
            return Restore(graph, file);
        }

        public static List<string> Restore(Flow_Graph graph, Layout_File file)
        {
            var warnings = new List<string>();
            graph.Clear();
            var nodes = new Dictionary<int, Flow_Node>();
            foreach (var entry in file.Nodes)
            {
                try
                {
                    var node = Create(entry.Type, entry.Title, entry.Background, entry.Foreground, entry.State);
                    node.X = entry.X;
                    node.Y = entry.Y;
                    node.Is_Collapsed = entry.Collapsed;
                    graph.Add_Node(node);
                    nodes[entry.Id] = node;
                }
                catch (Exception ex)
                {
                    warnings.Add($"Node '{entry.Title}' ({entry.Type}) could not be restored: {ex.Message}");
                }
            }
            foreach (var c in file.Connections)
            {
                if (nodes.TryGetValue(c.From_Node, out var from) && nodes.TryGetValue(c.To_Node, out var to)
                    && c.From_Port >= 0 && c.From_Port < from.Outputs.Count && c.To_Port >= 0 && c.To_Port < to.Inputs.Count)
                {
                    if (graph.Connect(from.Outputs[c.From_Port], to.Inputs[c.To_Port]) == null)
                        warnings.Add($"Connection {from.Title} -> {to.Title} was skipped (it would create a loop).");
                }
                else
                {
                    warnings.Add("A connection refers to a node or port that does not exist and was skipped.");
                }
            }
            return warnings;
        }

        /// <summary>Creates a node from its saved type and settings.</summary>
        public static Flow_Node Create(string type, string title, string background, string foreground, IDictionary<string, string> s)
        {
            string Get(string key, string fallback = "") => s != null && s.TryGetValue(key, out var v) ? v : fallback;
            int Int(string key, int fallback = 0) => int.TryParse(Get(key), NumberStyles.Integer, Inv, out var v) ? v : fallback;
            double Dbl(string key, double fallback = 0) => double.TryParse(Get(key), NumberStyles.Float, Inv, out var v) ? v : fallback;
            background ??= "#FF00B7F4";
            foreground ??= "#FFFFFFFF";
            string units = Get("Units", "V");

            Waveform_Math_Node math = null;
            Flow_Node node;
            switch (type)
            {
                case "Channel":
                    node = new Channel_Node(Int("Channel", 1), title, background, foreground);
                    break;
                case "Basic_Math":
                    node = math = new Basic_Math_Node(Int("Math_Type"), background, foreground, units);
                    break;
                case "Value_Math":
                    node = math = new Value_Math_Node(Int("Math_Type"), Dbl("Math_Value"), background, foreground, units);
                    break;
                case "Waveform_Shift":
                    node = math = new Waveform_Shift_Node(Int("Direction"), Int("Shift_Value"), background, foreground, units);
                    break;
                case "Custom_Expression":
                    node = math = new Custom_Expression_Node(title, (NodeCategory)Int("Category", (int)NodeCategory.Math_Expressions), background, foreground, units,
                                                             Get("Library", "Slow"), Get("Expression"), Get("Output_Name", "Output"),
                                                             Get("Inputs", "x1").Split('\u001F'));
                    break;
                case "Graph":
                    var kind = Enum.TryParse<Graph_Kind>(Get("Kind"), out var k) ? k : Graph_Kind.YT;
                    var graph_Node = new Graph_Node(kind, background, foreground, units);
                    for (int i = 0; i < graph_Node.Inputs.Count; i++)
                    {
                        string n = "Input_" + (i + 1);
                        graph_Node.Inputs[i].Name = Get(n + "_Name", graph_Node.Inputs[i].Name);
                        graph_Node.Settings[i].Color = Get(n + "_Color", graph_Node.Settings[i].Color);
                        graph_Node.Settings[i].Bucket_Count = Int(n + "_Buckets", graph_Node.Settings[i].Bucket_Count);
                    }
                    node = graph_Node;
                    break;
                default:
                    throw new NotSupportedException("Unknown node type " + type);
            }
            if (math != null && s != null && s.ContainsKey("Primary_Input")) math.Primary_Input = Int("Primary_Input", 1);
            if (!string.IsNullOrEmpty(title)) node.Title = title; //keeps names the user gave the node
            return node;
        }

        //---------------------------------------------------------------- NodeMath (.node) import

        /// <summary>Converts a NodeMath layout (the "@@@"-separated .node format) into a NodifyMath layout.</summary>
        public static Layout_File Import_NodeMath(IEnumerable<string> lines)
        {
            var list = lines.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            if (list.Count == 0) throw new FormatException("The file is empty.");
            var header = list[0].Split(',');
            if (header.Length < 4 || header[0] != "Total Nodes") throw new FormatException("This is not a NodeMath layout file.");
            int node_Count = int.Parse(header[1], Inv);
            int connection_Count = int.Parse(header[3], Inv);
            if (list.Count < 1 + node_Count + connection_Count) throw new FormatException("The layout file is incomplete.");

            var file = new Layout_File();
            var lookup = new List<(string Name, double X, double Y, Layout_Node Node, string[] Inputs, string[] Outputs)>();

            for (int i = 1; i <= node_Count; i++)
            {
                var f = list[i].Split(new[] { "@@@" }, StringSplitOptions.None);
                var node = new Layout_Node { Id = i, Title = f[1], X = P(f[2]), Y = P(f[3]) };
                string[] inputs = Array.Empty<string>(), outputs = { "Output" };
                string type = f[0];

                if (type.StartsWith("Channel_") && type.EndsWith("_Node_ViewModel"))
                {
                    node.Type = "Channel";
                    node.State["Channel"] = type.Substring(8, type.Length - 8 - 15);
                    node.Background = f[5];
                    node.Foreground = f[6];
                    node.Collapsed = f[7] == "True";
                }
                else switch (type)
                {
                    case "Basic_Math_ViewModel":
                        node.Type = "Basic_Math";
                        node.State["Math_Type"] = f[5];
                        (node.Background, node.Foreground, node.State["Units"], node.Collapsed) = (f[6], f[7], f[8], f[9] == "True");
                        inputs = new[] { "X1", "X2" };
                        break;
                    case "Basic_ValueMath_ViewModel":
                        node.Type = "Value_Math";
                        node.State["Math_Type"] = f[5];
                        node.State["Math_Value"] = P(f[6]).ToString("R", Inv);
                        (node.Background, node.Foreground, node.State["Units"], node.Collapsed) = (f[7], f[8], f[9], f[10] == "True");
                        inputs = new[] { "X1" };
                        break;
                    case "Basic_Waveform_Shift_ViewModel":
                        node.Type = "Waveform_Shift";
                        node.State["Direction"] = f[5];
                        node.State["Shift_Value"] = f[6];
                        (node.Background, node.Foreground, node.State["Units"], node.Collapsed) = (f[7], f[8], f[9], f[10] == "True");
                        inputs = new[] { "X1" };
                        break;
                    case "YT_Inputs_1_ViewModel":
                    case "FFT_Inputs_1_ViewModel":
                        node.Type = "Graph";
                        node.State["Kind"] = type.StartsWith("YT") ? "YT" : "FFT";
                        (node.Background, node.Foreground, node.State["Units"], node.Collapsed) = (f[5], f[6], f[7], f[8] == "True");
                        node.State["Input_1_Name"] = f[9];
                        node.State["Input_1_Color"] = f[10];
                        inputs = new[] { f[9] };
                        outputs = Array.Empty<string>();
                        break;
                    case "Histogram_Inputs_1_ViewModel":
                        node.Type = "Graph";
                        node.State["Kind"] = "Histogram";
                        (node.Background, node.Foreground, node.State["Units"], node.Collapsed) = (f[5], f[6], f[7], f[8] == "True");
                        (node.State["Input_1_Name"], node.State["Input_1_Color"], node.State["Input_1_Buckets"]) = (f[9], f[10], f[11]);
                        inputs = new[] { f[9] };
                        outputs = Array.Empty<string>();
                        break;
                    case "Histogram_Inputs_2_ViewModel":
                        node.Type = "Graph";
                        node.State["Kind"] = "Histogram_2_Inputs";
                        (node.Background, node.Foreground, node.State["Units"], node.Collapsed) = (f[5], f[6], f[7], f[8] == "True");
                        (node.State["Input_1_Name"], node.State["Input_1_Color"], node.State["Input_1_Buckets"]) = (f[9], f[10], f[11]);
                        (node.State["Input_2_Name"], node.State["Input_2_Color"], node.State["Input_2_Buckets"]) = (f[12], f[13], f[14]);
                        inputs = new[] { f[9], f[12] };
                        outputs = Array.Empty<string>();
                        break;
                    default:
                        if (type.StartsWith("Custom_Math_Expression_ViewModel_"))
                        {
                            node.Type = "Custom_Expression";
                            node.State["Category"] = f[4];
                            (node.Background, node.Foreground, node.State["Units"], node.Collapsed) = (f[5], f[6], f[7], f[8] == "True");
                            node.State["Library"] = f[9];
                            node.State["Expression"] = f[10];
                            node.State["Output_Name"] = f[11];
                            inputs = f.Skip(12).ToArray();
                            node.State["Inputs"] = string.Join("\u001F", inputs);
                            outputs = new[] { f[11] };
                            break;
                        }
                        throw new FormatException("Unknown NodeMath node type " + type);
                }
                file.Nodes.Add(node);
                lookup.Add((f[1], node.X, node.Y, node, inputs, outputs));
            }

            for (int i = 1 + node_Count; i < 1 + node_Count + connection_Count; i++)
            {
                var f = list[i].Split(new[] { "@@@" }, StringSplitOptions.None);
                var from = lookup.FirstOrDefault(n => n.Name == f[0] && n.X == P(f[1]) && n.Y == P(f[2]));
                var to = lookup.FirstOrDefault(n => n.Name == f[4] && n.X == P(f[5]) && n.Y == P(f[6]));
                if (from.Node == null || to.Node == null) continue;
                int out_Port = Math.Max(0, Array.IndexOf(from.Outputs, f[3]));
                int in_Port = Array.IndexOf(to.Inputs, f[7]);
                if (in_Port < 0) continue;
                file.Connections.Add(new Layout_Connection { From_Node = from.Node.Id, From_Port = out_Port, To_Node = to.Node.Id, To_Port = in_Port });
            }
            return file;
        }

        private static double P(string text) => double.Parse(text, NumberStyles.Float, Inv);
    }
}
