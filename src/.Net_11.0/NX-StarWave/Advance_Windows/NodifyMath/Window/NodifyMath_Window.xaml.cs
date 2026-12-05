using MahApps.Metro.Controls;
using Node_Model_Classes;
using NodeNetwork_Math;
using Nodify;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NodifyMath
{
    /// <summary>
    /// Node-based waveform math built on the Nodify editor. Same nodes and features as NodeMath:
    /// oscilloscope and remote channels, basic / value / shift math, custom expressions, YT / FFT / histogram graphs,
    /// layouts, draw mode and output log.
    /// </summary>
    public partial class NodifyMath_Window : MetroWindow, INotifyPropertyChanged, ICustom_Math_Expression_Node_Host
    {
        //Filled by the main window (oscilloscope channels 1 to 4)
        public BlockingCollection<All_Channels_Data> All_Channels_Data_Queue = new BlockingCollection<All_Channels_Data>();
        //Filled by the remote channel poller (channels 5 to 12)
        private readonly BlockingCollection<Remote_Channel_Waveform_Model_Class> Remote_Channels_Data_Queue = new BlockingCollection<Remote_Channel_Waveform_Model_Class>();

        public Flow_Graph Graph { get; } = new Flow_Graph();
        public Node_Palette Palette { get; } = new Node_Palette();
        public ObservableCollection<Flow_Node> Selected_Nodes { get; } = new ObservableCollection<Flow_Node>();
        public Remote_Channels_Settings Remote { get; } = new Remote_Channels_Settings();

        private readonly string[] Channel_Colors;
        private System.Timers.Timer Waveform_Data_Process;

        public NodifyMath_Window(string CH1_Color, string CH2_Color, string CH3_Color, string CH4_Color)
        {
            Channel_Colors = new[] { "", CH1_Color, CH2_Color, CH3_Color, CH4_Color };
            Graph.Log = Insert_Log;

            InitializeComponent();
            DataContext = this;

            Connect_Command = new Relay_Command(p => Connect((ValueTuple<object, object>)p), p => p is ValueTuple<object, object> t && t.Item1 is Flow_Port && t.Item2 is Flow_Port);
            Remove_Connection_Command = new Relay_Command(p => { if (p is Flow_Connection c) Graph.Disconnect(c); });
            Disconnect_Connector_Command = new Relay_Command(p => { if (p is Flow_Port port) Graph.Disconnect_Port(port); });
            Delete_Selection_Command = new Relay_Command(Delete_Selection);

            Set_Initial_NodeEditor_Theme();
            Update_Editor_Background();
            Fill_Palette();
            Remote.Changed += Remote_Channel_Changed;

            Waveform_Data_Process = new System.Timers.Timer(20) { AutoReset = false };
            Waveform_Data_Process.Elapsed += (s, e) => Process_Incoming_Waveforms();
            Waveform_Data_Process.Start();
            Initialize_Remote_Channels();

            AutoLoad_Custom_Expressions();
            AutoLoad_Remote_Channels_Config();
            Insert_Log("NodifyMath ready. Drag nodes from the list (or right-click the canvas), connect outputs to inputs. Alt+click a wire to remove it, Delete removes selected nodes.", 3);
        }

        //---------------------------------------------------------------- incoming waveforms

        private void Process_Incoming_Waveforms()
        {
            try
            {
                while (All_Channels_Data_Queue.TryTake(out var data))
                {
                    Push(1, data.CH1);
                    Push(2, data.CH2);
                    Push(3, data.CH3);
                    Push(4, data.CH4);
                }
                while (Remote_Channels_Data_Queue.TryTake(out var remote))
                {
                    Graph.Push_Channel(remote.Channel_ID, new Node_Waveform_Model(Graph.Next_Unique_ID(), remote.Data_Points, remote.Total_Time, remote.Start_Time, remote.Stop_Time,
                                                                                  remote.Waveform_X_Data, remote.Waveform_Y_Data, remote.Channel_Info));
                }
            }
            catch (Exception ex)
            {
                Insert_Log("Waveform Data could not be processed: " + ex.Message, 1);
            }
            finally
            {
                try { Waveform_Data_Process?.Start(); }
                catch (ObjectDisposedException) { } // window closed meanwhile
            }
        }

        private void Push(int channel, Channel_Waveform_Data ch)
        {
            if (ch == null || !ch.Valid) return;
            Graph.Push_Channel(channel, new Node_Waveform_Model(Graph.Next_Unique_ID(), ch.Data_Points, ch.Total_Time, ch.Start_Time, ch.Stop_Time, ch.X_Data, ch.Y_Data, ch.Channel_Info));
        }

        //---------------------------------------------------------------- palette

        private void Fill_Palette()
        {
            for (int ch = 1; ch <= 4; ch++)
            {
                int c = ch;
                Palette.Add_Or_Replace(new Palette_Entry("Channel " + c, NodeCategory.Oscilloscope_Channels, "Waveform of oscilloscope channel " + c,
                                                         Channel_Colors[c], () => new Channel_Node(c, "Channel " + c, Channel_Colors[c])));
            }
            string[] ops = { "Addition (X1 + X2)", "Subtraction (X1 - X2)", "Multiplication (X1 * X2)", "Division (X1 / X2)" };
            for (int i = 0; i < ops.Length; i++)
            {
                int t = i;
                Palette.Add_Or_Replace(new Palette_Entry(ops[i], NodeCategory.Basic_Math, "Sample-by-sample math on two waveforms", "#FF00B7F4", () => new Basic_Math_Node(t)));
            }
            Palette.Add_Or_Replace(new Palette_Entry("X1 with a Value", NodeCategory.Basic_Math, "Add, subtract, multiply or divide a waveform by a constant", "#FF00B7F4", () => new Value_Math_Node()));
            Palette.Add_Or_Replace(new Palette_Entry("Waveform Shift", NodeCategory.Basic_Math, "Rotate the samples left or right", "#FF00B7F4", () => new Waveform_Shift_Node()));
            Palette.Add_Or_Replace(new Palette_Entry("YT Graph", NodeCategory.YT_Graphs, "Shows its input in a YT graph window", "#FF7B68EE", () => new Graph_Node(Graph_Kind.YT)));
            Palette.Add_Or_Replace(new Palette_Entry("Scope Display (4 inputs)", NodeCategory.YT_Graphs, "LeCroy WaveRunner-style display: C1-C4 on dockable grids with measurements", "#FF2B4E8C", () => new Graph_Node(Graph_Kind.Scope_Display, "#FF2B4E8C")));
            Palette.Add_Or_Replace(new Palette_Entry("FFT Graph", NodeCategory.FFT_Graphs, "Shows the spectrum of its input", "#FF7B68EE", () => new Graph_Node(Graph_Kind.FFT)));
            Palette.Add_Or_Replace(new Palette_Entry("Histogram (1 input)", NodeCategory.Histogram_Graphs, "Histogram of its input", "#FF7B68EE", () => new Graph_Node(Graph_Kind.Histogram)));
            Palette.Add_Or_Replace(new Palette_Entry("Histogram (2 inputs)", NodeCategory.Histogram_Graphs, "Two histograms in one window", "#FF7B68EE", () => new Graph_Node(Graph_Kind.Histogram_2_Inputs)));
        }

        /// <summary>Called by the Create Custom Math Expression window and when loading expression files.</summary>
        public void Add_Custom_Math_Expression_Node_depending_on_Total_Inputs(Create_Custom_Math_Expression_Node.Custom_Math_Expression_Node_Data data)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    Custom_Expression_Node.From_Data(data); //validates before listing
                    Palette.Add_Or_Replace(new Palette_Entry(data.Expression_Name, (NodeCategory)data.Category, data.Expression, data.Background,
                                                             () => Custom_Expression_Node.From_Data(data), "Expression:" + data.Expression_Name));
                }
                catch (Exception ex)
                {
                    Insert_Log("Could not add custom expression '" + data.Expression_Name + "': " + ex.Message, 1);
                }
            }));
        }

        private void Remote_Channel_Changed(int channel)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                string name = Remote.Names[channel];
                string color = Remote.Colors[channel];
                if (Remote.Enabled[channel])
                {
                    Palette.Add_Or_Replace(new Palette_Entry(name, NodeCategory.Oscilloscope_Channels, "Remote channel " + channel + " (web server)", color,
                                                             () => new Channel_Node(channel, Remote.Names[channel], Remote.Colors[channel]), "Remote:" + channel));
                }
                foreach (var node in Graph.Nodes.OfType<Channel_Node>().Where(n => n.Channel_Number == channel))
                {
                    node.Background_Hex = color;
                }
            }));
        }

        private void Add_From_Palette(Palette_Entry entry, Point location)
        {
            if (entry == null) return;
            try
            {
                var node = entry.Create();
                node.Location = location;
                node.Is_Collapsed = false;
                Graph.Add_Node(node);
            }
            catch (Exception ex)
            {
                Insert_Log("Could not add node: " + ex.Message, 1);
            }
        }

        private Point Viewport_Center()
        {
            var size = Nodify_Editor.ViewportSize;
            var loc = Nodify_Editor.ViewportLocation;
            //Small offset per node so several double-clicks don't stack exactly
            double offset = (Graph.Nodes.Count % 8) * 20;
            return new Point(loc.X + size.Width / 2 - 100 + offset, loc.Y + size.Height / 2 - 60 + offset);
        }

        private void Palette_Item_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Palette_Entry entry) Add_From_Palette(entry, Viewport_Center());
        }

        private void Palette_List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (sender as ListBox)?.SelectedItem is Palette_Entry entry)
            {
                Add_From_Palette(entry, Viewport_Center());
                e.Handled = true;
            }
        }

        private Point Drag_Start;

        private void Palette_Item_MouseDown(object sender, MouseButtonEventArgs e) => Drag_Start = e.GetPosition(this);

        private void Palette_Item_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || (sender as FrameworkElement)?.DataContext is not Palette_Entry entry) return;
            var delta = e.GetPosition(this) - Drag_Start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(Palette_Entry), entry), DragDropEffects.Copy);
        }

        private void Editor_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(typeof(Palette_Entry)) is Palette_Entry entry)
            {
                Add_From_Palette(entry, Nodify_Editor.GetLocationInsideEditor(e));
                e.Handled = true;
            }
        }

        //Right-click menu: on a node, actions for that node; on the canvas, add any node at the mouse position
        private Point Context_Menu_Location;

        private void Editor_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            Context_Menu_Location = Nodify_Editor.MouseLocation;
            var menu = Nodify_Editor.ContextMenu;
            menu.Items.Clear();

            var node = Node_Under(e.OriginalSource as DependencyObject);
            if (node != null)
            {
                Fill_Node_Menu(menu, node);
                return;
            }

            var add = new MenuItem { Header = "Add Node Here" };
            foreach (var group in Palette.Entries.GroupBy(x => x.Category).OrderBy(g => g.Key))
            {
                var category = new MenuItem { Header = Palette_Entry.Category_Display_Name(group.Key) };
                foreach (var entry in group)
                {
                    var item = new MenuItem { Header = entry.Name, ToolTip = entry.Description, Icon = Color_Chip(entry.Background_Hex) };
                    item.Click += (s, a) => Add_From_Palette(entry, Context_Menu_Location);
                    category.Items.Add(item);
                }
                add.Items.Add(category);
            }
            menu.Items.Add(add);
            menu.Items.Add(new Separator());
            Menu_Item(menu, "Delete Selected Nodes", () => Delete_Selected_Click(this, null), Selected_Nodes.Count > 0, "Del");
            Menu_Item(menu, "Fit to Screen", () => Fit_To_Screen_Click(this, null));
            menu.Items.Add(new Separator());
            Menu_Item(menu, "Copy Image", () => Copy_Editor_Image(false));
            Menu_Item(menu, "Save Image...", () => Save_Editor_Image(false));
        }

        /// <summary>The node whose visuals contain the element that was clicked, if any.</summary>
        private static Flow_Node Node_Under(DependencyObject element)
        {
            while (element != null)
            {
                if (element is FrameworkElement fe && fe.DataContext is Flow_Node n && element is ItemContainer) return n;
                element = element is Visual || element is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            }
            return null;
        }

        private void Fill_Node_Menu(ContextMenu menu, Flow_Node node)
        {
            menu.Items.Add(new MenuItem { Header = node.Title, IsEnabled = false, Icon = Color_Chip(node.Background_Hex), FontWeight = FontWeights.SemiBold });
            menu.Items.Add(new Separator());
            Menu_Item(menu, node.Is_Collapsed ? "Expand" : "Collapse", () => node.Is_Collapsed = !node.Is_Collapsed);
            if (node is Waveform_Node w)
                Menu_Item(menu, w.Show_Settings ? "Hide Settings" : "Show Settings", () => { node.Is_Collapsed = false; w.Show_Settings = !w.Show_Settings; });
            if (node is Graph_Node g)
                Menu_Item(menu, "Open Graph Window", () => g.Open_Graph_Command.Execute(null), !g.Window.Is_Open);
            if (node is Waveform_Math_Node m)
            {
                Menu_Item(menu, "Open YT Graph", () => m.Open_YT_Command.Execute(null), !m.YT_Window.Is_Open);
                Menu_Item(menu, "Open FFT Graph", () => m.Open_FFT_Command.Execute(null), !m.FFT_Window.Is_Open);
                Menu_Item(menu, "Open Histogram", () => m.Open_Histogram_Command.Execute(null), !m.Histogram_Window.Is_Open);
            }
            menu.Items.Add(new Separator());
            bool wired = node.Inputs.Concat(node.Outputs).Any(p => p.Is_Connected);
            Menu_Item(menu, "Disconnect All Wires", () => { foreach (var p in node.Inputs.Concat(node.Outputs).ToList()) Graph.Disconnect_Port(p); }, wired);
            Menu_Item(menu, "Delete Node", () => Graph.Remove_Node(node), true, "Del");
        }

        private static MenuItem Menu_Item(ItemsControl parent, string header, Action action, bool enabled = true, string gesture = null)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled, InputGestureText = gesture ?? "" };
            item.Click += (s, a) => action();
            parent.Items.Add(item);
            return item;
        }

        private static readonly Hex_To_Brush_Converter Chip_Converter = new Hex_To_Brush_Converter();

        private static FrameworkElement Color_Chip(string hex) => new Border
        {
            Width = 12,
            Height = 12,
            CornerRadius = new CornerRadius(3),
            Background = (Brush)Chip_Converter.Convert(hex, typeof(Brush), null, System.Globalization.CultureInfo.InvariantCulture),
        };

        //---------------------------------------------------------------- editor commands

        public ICommand Connect_Command { get; }
        public ICommand Remove_Connection_Command { get; }
        public ICommand Disconnect_Connector_Command { get; }
        public ICommand Delete_Selection_Command { get; }

        private void Connect((object Source, object Target) pending)
        {
            if (pending.Source is Flow_Port a && pending.Target is Flow_Port b)
            {
                if (Graph.Connect(a, b) == null)
                {
                    if (a.Is_Input == b.Is_Input) Insert_Log("Connect an output to an input.", 2);
                    else if (a.Node != b.Node) Insert_Log("That connection would create a loop.", 2);
                }
            }
        }

        private void Delete_Selection()
        {
            //The Delete key while editing a node's text box edits the text, not the graph
            if (Keyboard.FocusedElement is TextBox) return;
            foreach (var node in Selected_Nodes.ToList()) Graph.Remove_Node(node);
        }

        private void Delete_Selected_Click(object sender, RoutedEventArgs e)
        {
            foreach (var node in Selected_Nodes.ToList()) Graph.Remove_Node(node);
        }

        private void Fit_To_Screen_Click(object sender, RoutedEventArgs e) => EditorCommands.FitToScreen.Execute(null, Nodify_Editor);

        private void Update_Some_Inputs_Click(object sender, RoutedEventArgs e) => Graph.Update_When_Some_Inputs_Update = ((MenuItem)sender).IsChecked;

        //---------------------------------------------------------------- view model

        private bool NodeEditor_Enable_ = true;
        public bool NodeEditor_Enable
        {
            get => NodeEditor_Enable_;
            set { NodeEditor_Enable_ = value; NotifyPropertyChanged(); }
        }

        private Brush NodeEditor_Background_ = Frozen("#FF1B1D21");
        public Brush NodeEditor_Background
        {
            get => NodeEditor_Background_;
            set { NodeEditor_Background_ = value; NotifyPropertyChanged(); }
        }

        private string NodeEditor_Background_String_ = "#FF1B1D21";
        public string NodeEditor_Background_String
        {
            get => NodeEditor_Background_String_;
            set { NodeEditor_Background_String_ = value; NodeEditor_Background = Frozen(value); Update_Editor_Background(); NotifyPropertyChanged(); }
        }

        private Brush NodeEditor_Grid_ = Frozen("#FF4A505A");
        public Brush NodeEditor_Grid
        {
            get => NodeEditor_Grid_;
            set { NodeEditor_Grid_ = value; NotifyPropertyChanged(); }
        }

        private string NodeEditor_Grid_String_ = "#FF4A505A";
        public string NodeEditor_Grid_String
        {
            get => NodeEditor_Grid_String_;
            set { NodeEditor_Grid_String_ = value; NodeEditor_Grid = Frozen(value); Update_Editor_Background(); NotifyPropertyChanged(); }
        }

        private string Draw_Mode_Custom_Selected_Color_ = "#ff8c00";
        public string Draw_Mode_Custom_Selected_Color
        {
            get => Draw_Mode_Custom_Selected_Color_;
            set { Draw_Mode_Custom_Selected_Color_ = value; Draw_Mode_Tool_Tip_Custom_Color_Set(value); NotifyPropertyChanged(); }
        }

        private ObservableCollection<TextBlock> Output_Log_ = new ObservableCollection<TextBlock>();
        public ObservableCollection<TextBlock> Output_Log
        {
            get => Output_Log_;
            set { Output_Log_ = value; NotifyPropertyChanged(); }
        }

        private static Brush Frozen(string hex)
        {
            try
            {
                var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
                brush.Freeze();
                return brush;
            }
            catch (Exception)
            {
                return Brushes.Black;
            }
        }

        /// <summary>The canvas is dark in both application themes (nodes are designed for it).</summary>
        private void Set_Initial_NodeEditor_Theme()
        {
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged([CallerMemberName] string propertyName = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
