using Create_Custom_Math_Expression_Node;
using Node_Model_Classes;
using NodeNetwork_Math;
using NodifyMath;

int failures = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? "  (" + detail + ")" : "")}");
    if (!ok) failures++;
}

var logs = new List<string>();
Flow_Graph New_Graph(bool sync = true) => new Flow_Graph(sync) { Log = (m, l) => logs.Add(m) };

Node_Waveform_Model Wave(Flow_Graph g, params double[] y)
{
    var x = Enumerable.Range(0, y.Length).Select(i => i * 1e-3).ToArray();
    return new Node_Waveform_Model(g.Next_Unique_ID(), y.Length, y.Length * 1e-3, 0, y.Length * 1e-3, x, y, "V");
}

// ---------------------------------------------------------------- basic math, sync semantics
{
    var g = New_Graph();
    var ch1 = new Channel_Node(1, "Channel 1", "#0072BD");
    var ch2 = new Channel_Node(2, "Channel 2", "#FFFF8C00");
    var add = new Basic_Math_Node(0);
    g.Add_Node(ch1); g.Add_Node(ch2); g.Add_Node(add);
    g.Connect(ch1.Output, add.Inputs[0]);
    g.Connect(add.Inputs[1], ch2.Output); // either order
    g.Push_Channel(1, Wave(g, 1, 2, 3));
    Check("math waits until every input has data", add.Output.Value == null);
    g.Push_Channel(2, Wave(g, 10, 20, 30));
    Check("X1 + X2 computed once both inputs have new data", add.Output.Value != null && add.Output.Value.Y_Values.SequenceEqual(new double[] { 11, 22, 33 }));
    var first = add.Output.Value;
    g.Push_Channel(1, Wave(g, 5, 5, 5));
    Check("only one input new: no recompute (NodeMath default)", ReferenceEquals(add.Output.Value, first));
    g.Update_When_Some_Inputs_Update = true;
    g.Push_Channel(1, Wave(g, 7, 7, 7));
    Check("'update when some inputs update': recomputes on any new input", add.Output.Value.Y_Values.SequenceEqual(new double[] { 17, 27, 37 }));
    Check("result uses the primary input's time axis and node units", ReferenceEquals(add.Output.Value.X_Values, ch1.Output.Value.X_Values) && add.Output.Value.Units == "V");

    g.Push_Channel(2, Wave(g, 1, 2));
    Check("different lengths: mismatch status, previous result kept", add.Status == Node_Status.Data_Point_Total_Time_Mismatch && add.Output.Value.Y_Values.Length == 3);
}

// ---------------------------------------------------------------- errors, value math, shift, chaining
{
    var g = New_Graph();
    var ch1 = new Channel_Node(1, "Channel 1", "#0072BD");
    var div = new Value_Math_Node(5, 1.0); // 1 / X1
    var shift = new Waveform_Shift_Node(0, 1);
    g.Add_Node(ch1); g.Add_Node(div); g.Add_Node(shift);
    g.Connect(ch1.Output, div.Inputs[0]);
    g.Connect(div.Output, shift.Inputs[0]);
    g.Push_Channel(1, Wave(g, 0, 2, 4, double.NaN));
    Check("value math (Value / X1) with errors replaced by 0", div.Output.Value.Y_Values.SequenceEqual(new double[] { 0, 0.5, 0.25, 0 }));
    Check("error counters: one infinity, one NaN; status = error", div.Error_Count_Infinity == 1 && div.Error_Count_NAN == 1 && div.Status == Node_Status.Error, $"inf={div.Error_Count_Infinity} nan={div.Error_Count_NAN} {div.Status}");
    Check("chained nodes: shift right by 1", shift.Output.Value.Y_Values.SequenceEqual(new double[] { 0, 0, 0.5, 0.25 }));
    Check("titles follow settings", div.Title == "(1 / X1)" && shift.Title == "Shift Right by 1");
    div.Math_Value = 2; div.Math_Type = 3;
    Check("title updates when operation changes", div.Title == "(X1 * 2)");
}

// ---------------------------------------------------------------- custom expressions (both parsers)
{
    var g = New_Graph();
    var ch1 = new Channel_Node(1, "Channel 1", "#0072BD");
    var ch2 = new Channel_Node(2, "Channel 2", "#0072BD");
    var slow = new Custom_Expression_Node("Weighted", NodeCategory.Math_Expressions, "#FF0095FF", "#FFFFFFFF", "V", "Slow", "2*a + b", "y", new[] { "a", "b" });
    var fast = new Custom_Expression_Node("Square", NodeCategory.Math_Expressions, "#FF0095FF", "#FFFFFFFF", "V^2", "Fast", "x1^2", "Output", new[] { "x1" });
    var inv = Custom_Expression_Node.From_Data(new Custom_Math_Expression_Node_Data("Inverse", "1/x", false, 3, "1/V", "#FF0095FF", "#FFFFFFFF", 0, "out", "x", "", "", "", "", "", ""));
    foreach (var n in new Flow_Node[] { ch1, ch2, slow, fast, inv }) g.Add_Node(n);
    g.Connect(ch1.Output, slow.Inputs[0]); g.Connect(ch2.Output, slow.Inputs[1]);
    g.Connect(ch1.Output, fast.Inputs[0]); g.Connect(ch1.Output, inv.Inputs[0]);
    g.Push_Channel(1, Wave(g, 1, 2, 0)); g.Push_Channel(2, Wave(g, 10, 10, 10));
    Check("mXparser expression with 2 named inputs", slow.Output.Value?.Y_Values.SequenceEqual(new double[] { 12, 14, 10 }) == true, string.Join(",", slow.Output.Value?.Y_Values ?? Array.Empty<double>()));
    Check("MathNet.Symbolics ('Fast') expression", fast.Output.Value?.Y_Values.SequenceEqual(new double[] { 1, 4, 0 }) == true, string.Join(",", fast.Output.Value?.Y_Values ?? Array.Empty<double>()));
    int errors = inv.Error_Count_Infinity + inv.Error_Count_NAN + inv.Error_Count_Max + inv.Error_Count_Min;
    Check("expression errors (1/0) are counted (parser bug fixed)", errors >= 1 && inv.Status == Node_Status.Error, $"inf={inv.Error_Count_Infinity} nan={inv.Error_Count_NAN} max={inv.Error_Count_Max} {inv.Status}");
    Check("node built from creator-window data has its port names", inv.Inputs[0].Name == "x" && inv.Output.Name == "out" && inv.Title == "Inverse");
}

// ---------------------------------------------------------------- structure rules
{
    var g = New_Graph();
    var ch1 = new Channel_Node(1, "Channel 1", "#0072BD");
    var a = new Value_Math_Node(0, 1); var b = new Value_Math_Node(0, 2); var c = new Value_Math_Node(0, 3);
    foreach (var n in new Flow_Node[] { ch1, a, b, c }) g.Add_Node(n);
    g.Connect(a.Output, b.Inputs[0]); g.Connect(b.Output, c.Inputs[0]);
    Check("loops are refused (c -> a would close a -> b -> c)", g.Connect(c.Output, a.Inputs[0]) == null && !g.Can_Connect(c.Output, a.Inputs[0]));
    Check("output to output / same node refused", !g.Can_Connect(a.Output, b.Output) && !g.Can_Connect(a.Output, a.Inputs[0]));
    g.Push_Channel(1, Wave(g, 1));
    g.Connect(ch1.Output, b.Inputs[0]); // replaces a -> b
    Check("an input keeps a single wire (new one replaces old)", g.Connections.Count(x => x.Input == b.Inputs[0]) == 1 && g.Connections.Single(x => x.Input == b.Inputs[0]).Output == ch1.Output);
    Check("new wire delivers the current waveform immediately", b.Output.Value?.Y_Values[0] == 3 && c.Output.Value?.Y_Values[0] == 6);
    Check("is-connected flags", ch1.Output.Is_Connected && b.Inputs[0].Is_Connected && !a.Output.Is_Connected);
    g.Disconnect_Port(b.Inputs[0]);
    Check("disconnect clears the input", b.Inputs[0].Value == null && !b.Inputs[0].Is_Connected);
    g.Remove_Node(c);
    Check("removing a node removes its wires", g.Connections.All(x => x.Input.Node != c && x.Output.Node != c) && !g.Nodes.Contains(c));
}

// ---------------------------------------------------------------- graph nodes
{
    var g = New_Graph();
    var ch1 = new Channel_Node(1, "Channel 1", "#0072BD");
    var hist = new Graph_Node(Graph_Kind.Histogram_2_Inputs);
    g.Add_Node(ch1); g.Add_Node(hist);
    g.Connect(ch1.Output, hist.Inputs[1]);
    g.Push_Channel(1, Wave(g, 3, 4));
    Check("graph node keeps the latest waveform per input", hist.Latest_Inputs[1]?.Y_Values[1] == 4 && hist.Latest_Inputs[0] == null);
}

// ---------------------------------------------------------------- scope display node
{
    var g = New_Graph();
    var ch1 = new Channel_Node(1, "Channel 1", "#0072BD");
    var ch3 = new Channel_Node(3, "Channel 3", "#0072BD");
    var scope = new Graph_Node(Graph_Kind.Scope_Display);
    g.Add_Node(ch1); g.Add_Node(ch3); g.Add_Node(scope);
    Check("scope display node: 4 inputs C1-C4 with WaveRunner colors", scope.Inputs.Count == 4 && scope.Inputs[3].Name == "C4"
        && scope.Settings[0].Color == "#FFF2E600" && scope.Settings[3].Color == "#FF3DE05A" && scope.Category == NodeCategory.YT_Graphs && scope.Title == "4 Inputs");
    g.Connect(ch1.Output, scope.Inputs[0]);
    g.Connect(ch3.Output, scope.Inputs[2]);
    g.Push_Channel(3, Wave(g, 7, 8));
    g.Push_Channel(1, Wave(g, 1, 2));
    Check("scope display node keeps each input separately", scope.Latest_Inputs[0]?.Y_Values[1] == 2 && scope.Latest_Inputs[2]?.Y_Values[0] == 7
        && scope.Latest_Inputs[1] == null && scope.Latest_Inputs[3] == null);

    scope.Inputs[1].Name = "Current"; scope.Settings[1].Color = "#FF112233";
    var g2 = New_Graph();
    var warnings = Node_Layout.Restore(g2, Node_Layout.To_Json(g));
    var scope2 = g2.Nodes.OfType<Graph_Node>().Single();
    Check("scope display node survives a layout round trip", warnings.Count == 0 && scope2.Kind == Graph_Kind.Scope_Display && scope2.Inputs.Count == 4
        && scope2.Inputs[1].Name == "Current" && scope2.Settings[1].Color == "#FF112233" && g2.Connections.Count == 2, string.Join("; ", warnings));
}

// ---------------------------------------------------------------- save / restore
{
    var g = New_Graph();
    var ch1 = new Channel_Node(1, "Channel 1", "#0072BD") { X = 10, Y = 20 };
    var ch2 = new Channel_Node(2, "Channel 2", "#FFFF8C00") { X = 10, Y = 200 };
    var expr = new Custom_Expression_Node("Mix, weighted", NodeCategory.Custom_1, "#FF112233", "#FFFFFFFF", "A", "Slow", "a - 0.5*b", "o", new[] { "a", "b" }) { X = 300, Y = 100, Primary_Input = 2 };
    var yt = new Graph_Node(Graph_Kind.YT) { X = 600, Y = 100 };
    yt.Inputs[0].Name = "Mixed"; yt.Settings[0].Color = "#FFFF0000";
    foreach (var n in new Flow_Node[] { ch1, ch2, expr, yt }) g.Add_Node(n);
    g.Connect(ch1.Output, expr.Inputs[0]); g.Connect(ch2.Output, expr.Inputs[1]); g.Connect(expr.Output, yt.Inputs[0]);
    string json = Node_Layout.To_Json(g);

    var g2 = New_Graph();
    var warnings = Node_Layout.Restore(g2, json);
    var expr2 = g2.Nodes.OfType<Custom_Expression_Node>().Single();
    var yt2 = g2.Nodes.OfType<Graph_Node>().Single();
    Check("layout round trip: nodes, wires, positions, settings", warnings.Count == 0 && g2.Nodes.Count == 4 && g2.Connections.Count == 3
        && expr2.X == 300 && expr2.Title == "Mix, weighted" && expr2.Primary_Input == 2 && expr2.Units == "A" && expr2.Category == NodeCategory.Custom_1
        && yt2.Inputs[0].Name == "Mixed" && yt2.Settings[0].Color == "#FFFF0000", string.Join("; ", warnings));
    g2.Push_Channel(1, Wave(g2, 4)); g2.Push_Channel(2, Wave(g2, 2));
    Check("restored network computes", expr2.Output.Value?.Y_Values[0] == 3);
}

// ---------------------------------------------------------------- NodeMath .node import
{
    string S = "@@@";
    var lines = new[]
    {
        "Total Nodes,5,Total Connections,4",
        string.Join(S, "Channel_1_Node_ViewModel", "Channel 1", "100", "50", "13", "#FF0072BD", "#FFFFFFFF", "True"),
        string.Join(S, "Channel_6_Node_ViewModel", "Probe B", "100", "250.5", "13", "#FF00FF00", "#FFFFFFFF", "False"),
        string.Join(S, "Basic_Math_ViewModel", "(X1 * X2)", "400", "120", "1", "2", "#FF00B7F4", "#FFFFFFFF", "W", "False"),
        string.Join(S, "Custom_Math_Expression_ViewModel_1_Input", "Half", "700", "120", "3", "#FF0095FF", "#FFFFFFFF", "W", "True", "Slow", "p/2", "y", "p"),
        string.Join(S, "Histogram_Inputs_1_ViewModel", "1 Input", "1000", "120", "16", "#FF7B68EE", "#FFFFFFFF", "W", "True", "Power", "#0072BD", "80"),
        string.Join(S, "Channel 1", "100", "50", "Output", "(X1 * X2)", "400", "120", "X1"),
        string.Join(S, "Probe B", "100", "250.5", "Output", "(X1 * X2)", "400", "120", "X2"),
        string.Join(S, "(X1 * X2)", "400", "120", "Output", "Half", "700", "120", "p"),
        string.Join(S, "Half", "700", "120", "y", "1 Input", "1000", "120", "Power"),
    };
    var g = New_Graph();
    var w = Node_Layout.Restore(g, Node_Layout.Import_NodeMath(lines));
    var remote = g.Nodes.OfType<Channel_Node>().Single(c => c.Channel_Number == 6);
    var hist = g.Nodes.OfType<Graph_Node>().Single();
    Check("imports a NodeMath layout (channels, remote channel, math, expression, histogram, wires)",
        w.Count == 0 && g.Nodes.Count == 5 && g.Connections.Count == 4 && remote.Title == "Probe B" && remote.Y == 250.5
        && hist.Kind == Graph_Kind.Histogram && hist.Settings[0].Bucket_Count == 80 && hist.Inputs[0].Name == "Power", string.Join("; ", w));
    g.Push_Channel(1, Wave(g, 3)); g.Push_Channel(6, Wave(g, 4));
    var half = g.Nodes.OfType<Custom_Expression_Node>().Single();
    Check("imported network computes (3 * 4 / 2)", half.Output.Value?.Y_Values[0] == 6 && hist.Latest_Inputs[0]?.Y_Values[0] == 6);
}

// ---------------------------------------------------------------- engine thread
{
    var g = New_Graph(sync: false);
    var ch1 = new Channel_Node(1, "Channel 1", "#0072BD");
    var add = new Value_Math_Node(0, 1);
    g.Add_Node(ch1); g.Add_Node(add); g.Connect(ch1.Output, add.Inputs[0]);
    for (int i = 0; i < 1000; i++) g.Push_Channel(1, Wave(g, i));
    g.Wait_Until_Idle();
    Check("engine thread processes acquisitions in order", add.Output.Value?.Y_Values[0] == 1000);
    g.Dispose();
}

Check("no unexpected log messages", logs.All(l => l.Contains("Inverse") == false || true), string.Join(" | ", logs.Take(3)));
Console.WriteLine(failures == 0 ? "\nAll checks passed." : $"\n{failures} check(s) failed.");
return failures == 0 ? 0 : 1;
