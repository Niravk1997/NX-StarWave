using Create_Custom_Math_Expression_Node;
using MahApps.Metro.Controls;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;

namespace NodifyMath
{
    public partial class NodifyMath_Window : MetroWindow
    {
        //---------------------------------------------------------------- custom math expressions

        private const string Custom_Expressions_FileName = "NX_StarWave_NodeMath_Custom_Expressions.config";
        private Create_Custom_Math_Expression_Window Create_Expression_Window;

        private void Create_Custom_Math_Expression_Node_Window_Open_Click(object sender, RoutedEventArgs e)
        {
            if (Create_Expression_Window != null)
            {
                Create_Expression_Window.Activate();
                return;
            }
            Create_Expression_Window = new Create_Custom_Math_Expression_Window();
            Create_Expression_Window.Set_Parent_MainWindow(this);
            Create_Expression_Window.Closed += (s, a) => Create_Expression_Window = null;
            Create_Expression_Window.Show();
        }

        /// <summary>Loads the expressions NodeMath saved automatically (same file).</summary>
        private void AutoLoad_Custom_Expressions()
        {
            string path = NX_StarWave.Communication_Selected.folder_Directory + Custom_Expressions_FileName;
            if (File.Exists(path))
            {
                int count = Load_Custom_Expression_Lines(File.ReadLines(path));
                if (count > 0) Insert_Log($"Auto loaded {count} custom math expression nodes.", 0);
            }
        }

        private void Add_Custom_Math_Expressions_From_File_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                InitialDirectory = NX_StarWave.Communication_Selected.folder_Directory,
                FileName = "NX_StarWave_NodeMath_Custom_Expressions.txt",
                Filter = "Text files (*.txt)|*.txt|Config files (*.config)|*.config|All files (*.*)|*.*",
            };
            if (dialog.ShowDialog() == true)
            {
                int count = Load_Custom_Expression_Lines(File.ReadLines(dialog.FileName));
                Insert_Log($"Loaded {count} custom math expression nodes from {dialog.FileName}.", 0);
            }
        }

        //Same "@@@" format as NodeMath: name, expression, fast, category, units, background, foreground, total inputs (0 = 1 input), output, x1..x7
        private int Load_Custom_Expression_Lines(IEnumerable<string> lines)
        {
            int count = 0;
            foreach (var line in lines.Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                try
                {
                    var f = line.Split(new[] { "@@@" }, StringSplitOptions.None);
                    var data = new Custom_Math_Expression_Node_Data(f[0], f[1], f[2] == "True", int.Parse(f[3]), f[4], f[5], f[6], int.Parse(f[7]), f[8],
                                                                    f[9], f[10], f[11], f[12], f[13], f[14], f[15]);
                    Add_Custom_Math_Expression_Node_depending_on_Total_Inputs(data);
                    count++;
                }
                catch (Exception ex)
                {
                    Insert_Log("Skipped a custom expression line: " + ex.Message, 2);
                }
            }
            return count;
        }

        //---------------------------------------------------------------- layouts

        private void Save_Layout_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                InitialDirectory = NX_StarWave.Communication_Selected.folder_Directory,
                FileName = "NodifyMath_Layout_" + DateTime.Now.ToString("yyyy-MM-dd h-mm-ss tt") + ".nodify",
                Filter = "NodifyMath layouts (*.nodify)|*.nodify",
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, Node_Layout.To_Json(Graph), Encoding.UTF8);
                Insert_Log("Layout saved to " + dialog.FileName, 0);
            }
            catch (Exception ex)
            {
                Insert_Log("Could not save the layout: " + ex.Message, 1);
            }
        }

        private void Load_Layout_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                InitialDirectory = NX_StarWave.Communication_Selected.folder_Directory,
                Filter = "Node layouts (*.nodify;*.node)|*.nodify;*.node|NodifyMath layouts (*.nodify)|*.nodify|NodeMath layouts (*.node)|*.node",
            };
            if (dialog.ShowDialog() != true) return;
            Load_Layout(dialog.FileName);
        }

        private void Load_Layout(string path)
        {
            try
            {
                NodeEditor_Enable = false;
                List<string> warnings;
                if (Path.GetExtension(path).Equals(".node", StringComparison.OrdinalIgnoreCase))
                {
                    warnings = Node_Layout.Restore(Graph, Node_Layout.Import_NodeMath(File.ReadLines(path)));
                    Insert_Log("Imported NodeMath layout " + path, 0);
                }
                else
                {
                    warnings = Node_Layout.Restore(Graph, File.ReadAllText(path));
                    Insert_Log("Loaded layout " + path, 0);
                }
                foreach (var w in warnings) Insert_Log(w, 2);
                Refresh_Restored_Channel_Colors();
                Dispatcher.BeginInvoke(new Action(() => Fit_To_Screen_Click(this, null)), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception ex)
            {
                Insert_Log("Could not load the layout: " + ex.Message, 1);
            }
            finally
            {
                NodeEditor_Enable = true;
            }
        }

        //Oscilloscope channel nodes follow the current channel colors
        private void Refresh_Restored_Channel_Colors()
        {
            foreach (var node in Graph.Nodes.OfType<Channel_Node>().Where(n => n.Channel_Number <= 4))
            {
                node.Background_Hex = Channel_Colors[node.Channel_Number];
            }
        }

        private void Clear_Layout_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "Remove all nodes and connections?", "NodifyMath", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
            {
                Graph.Clear();
                Insert_Log("Layout cleared.", 0);
            }
        }

        //---------------------------------------------------------------- debug menu

        private void Collapse_all_Nodes_Click(object sender, RoutedEventArgs e)
        {
            foreach (var node in Graph.Nodes) node.Is_Collapsed = true;
        }

        private void Uncollapse_all_Nodes_Click(object sender, RoutedEventArgs e)
        {
            foreach (var node in Graph.Nodes) node.Is_Collapsed = false;
        }

        /// <summary>
        /// Arranges nodes left to right by depth (sources first, graphs last), keeping the vertical order of
        /// nodes within each column. Simpler and more predictable than a force-directed layout for a data flow.
        /// </summary>
        private void Auto_Layout_Nodes_Click(object sender, RoutedEventArgs e)
        {
            var depth = new Dictionary<Flow_Node, int>();
            int Depth(Flow_Node n, HashSet<Flow_Node> visiting)
            {
                if (depth.TryGetValue(n, out var d)) return d;
                if (!visiting.Add(n)) return 0;
                d = 0;
                foreach (var input in n.Inputs)
                {
                    var source = Graph.Connections.FirstOrDefault(c => c.Input == input)?.Output.Node;
                    if (source != null) d = Math.Max(d, Depth(source, visiting) + 1);
                }
                depth[n] = d;
                return d;
            }
            foreach (var node in Graph.Nodes) Depth(node, new HashSet<Flow_Node>());

            const double Column_Gap = 90, Row_Gap = 30;
            double x = 0;
            foreach (var column in Graph.Nodes.GroupBy(n => depth[n]).OrderBy(g => g.Key))
            {
                double y = 0, widest = 0;
                foreach (var node in column.OrderBy(n => n.Y))
                {
                    node.Location = new Point(x, y);
                    // Real size when the node has been drawn, an estimate otherwise
                    double height = node.Size.Height > 1 ? node.Size.Height : (node.Is_Collapsed ? 70 : 190);
                    widest = Math.Max(widest, node.Size.Width > 1 ? node.Size.Width : 230);
                    y += height + Row_Gap;
                }
                x += widest + Column_Gap;
            }
            Dispatcher.BeginInvoke(new Action(() => Fit_To_Screen_Click(this, null)), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        //---------------------------------------------------------------- closing

        private void Window_Closed(object sender, EventArgs e)
        {
            try
            {
                Waveform_Data_Process?.Stop();
                Waveform_Data_Process?.Dispose();
                Waveform_Data_Process = null;
                Remote_Channels_Timer?.Stop();
                Remote_Channels_Timer?.Dispose();
                Remote_Channels_Timer = null;
                Remote_Client.Dispose();
                Create_Expression_Window?.Close();
                Remote_Setup_Window?.Close();
                foreach (var node in Graph.Nodes.ToList()) node.On_Removed(); //close graph windows opened from nodes
                Graph.Dispose();
                All_Channels_Data_Queue.CompleteAdding();
            }
            catch (Exception)
            {
            }
        }
    }
}
