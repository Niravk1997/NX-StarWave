using Auto_Measurements;
using ControlzEx.Theming;
using MahApps.Metro.Controls;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;

namespace Scope_Display
{
    /// <summary>
    /// A LeCroy WaveRunner-style display for four waveform inputs: any number of 10 x 8 division grids that dock,
    /// tab, split and float (AvalonDock), a P1..P8 measurement table with statistics, and channel / timebase
    /// descriptor boxes. Fed by the "Scope Display" node in NodifyMath; Post() is the only thread-safe entry point.
    /// </summary>
    public partial class Scope_Display_Window : MetroWindow
    {
        internal readonly Scope_State State;
        private readonly string Default_Units;

        public ObservableCollection<Channel_Descriptor> Channel_Boxes { get; } = new ObservableCollection<Channel_Descriptor>();
        public ObservableCollection<Parameter_Column> Parameters { get; } = new ObservableCollection<Parameter_Column>();
        public Timebase_Descriptor Timebase { get; } = new Timebase_Descriptor();

        private readonly DispatcherTimer Refresh_Timer;
        private bool Running = true;
        private DateTime Last_Data = DateTime.MinValue;

        public Scope_Display_Window(string window_Title, string[] input_Names, string[] input_Colors, string units, Channel_Waveform_Data[] initial = null)
        {
            InitializeComponent();
            // Dark like the scope, whatever the application theme is: the theme goes into this window's own resources,
            // so menus, context menus and buttons in here turn dark and the rest of the application is unaffected.
            try { ThemeManager.Current.ChangeTheme(this, "Dark.Blue"); } catch (Exception) { }
            Title = string.IsNullOrWhiteSpace(window_Title) ? "Scope Display" : window_Title;
            Default_Units = string.IsNullOrWhiteSpace(units) ? "V" : units;
            State = new Scope_State(input_Names, input_Colors);

            for (int i = 0; i < Scope_State.Inputs; i++) Channel_Boxes.Add(new Channel_Descriptor(i));
            DataContext = this;
            Measurements_View.DataContext = this;
            Descriptors_View.DataContext = this;

            Dock.ActiveContentChanged += (s, e) => { if (Dock.ActiveContent is Scope_Grid_View g) Set_Active_Grid(g); };

            Loaded += (s, e) => Window_Loaded_Layout();

            if (initial != null)
                for (int i = 0; i < Math.Min(initial.Length, Scope_State.Inputs); i++)
                    if (initial[i] != null) State.Post(i, initial[i]);

            Refresh_Timer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(30) };
            Refresh_Timer.Tick += Refresh_Tick;
            Refresh_Timer.Start();
            Refresh_Descriptors();
        }

        /// <summary>Thread-safe: shows a new waveform on input 0..3 (keeps only the newest if the display is behind).</summary>
        public void Post(int input, Channel_Waveform_Data data) => State.Post(input, data);

        private void Apply_Defaults()
        {
            Reset_Parameters_To_Default();
            Apply_Preset(Grid_Preset.Single);
        }

        // ---------------------------------------------------------------- refresh loop

        private int Clock_Ticks;

        private void Refresh_Tick(object sender, EventArgs e)
        {
            if (++Clock_Ticks % 33 == 1)
            {
                Clock_Text.Text = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss", CultureInfo.InvariantCulture);
                if (Running) Run_State_Text.Text = (DateTime.Now - Last_Data).TotalSeconds < 2 ? "Running" : "Waiting";
            }
            if (!Running) return;

            int mask;
            try { mask = State.Take_Pending(); }
            catch (Exception) { return; }
            if (mask == 0) return;
            Last_Data = DateTime.Now;

            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                if ((mask & (1 << c)) == 0) continue;
                var ch = State.Channels[c];
                if (ch.Auto_Pending) Auto_Scale(c);
            }
            Measure(mask);
            Refresh_Descriptors();
            Redraw_Grids(mask);
        }

        private void Auto_Scale(int c)
        {
            var d = State.Latest[c];
            int n = Scope_State.Points(d);
            if (n == 0) { State.Channels[c].Auto_Pending = true; return; }
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double v = d.Y_Data[i];
                if (v < min) min = v;
                if (v > max) max = v;
            }
            Scope_Defaults.Auto_Scale(State.Channels[c], min, max);
            State.Touch();
        }

        internal string Units_Of(int c) => Scope_Math.Units_From_Info(State.Latest[c]?.Channel_Info, Default_Units);

        internal void Refresh_Descriptors()
        {
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                var box = Channel_Boxes[c];
                var ch = State.Channels[c];
                var d = State.Latest[c];
                string u = Units_Of(c);
                box.Name = ch.Name;
                box.Color = Scope_Grid_View.Brush_Of(ch.Visible ? ch.Color : "#FF5A5F66");
                box.Visible = ch.Visible;
                box.Units = u;
                box.Has_Data = d != null;
                box.Volts_Per_Div = Scope_Math.Format(ch.Volts_Per_Div, u, 3) + "/div";
                box.Offset = Scope_Math.Format(ch.Offset, u, 3) + " ofst";
                box.Points = d == null ? "no data" : Scope_State.Points(d).ToString("N0", CultureInfo.InvariantCulture) + " pts" + (ch.Visible ? "" : "  (off)");
            }
            Refresh_Timebase_Box();
        }

        private void Refresh_Timebase_Box()
        {
            var g = Active_Grid;
            if (g == null)
            {
                Timebase.Grid = "no grid"; Timebase.Delay = ""; Timebase.Time_Per_Div = ""; Timebase.Mode = ""; Timebase.Samples = "";
                return;
            }
            Timebase.Grid = g.Settings.Title;
            Timebase.Time_Per_Div = Scope_Math.Format(g.Time_Per_Div, "s", 3) + "/div";
            Timebase.Delay = Scope_Math.Format(g.Center_Time, "s", 4);
            Timebase.Mode = g.Is_Auto_Timebase ? "Whole record" : "Zoomed";
            // Sample count / rate of the first input with data shown in this grid.
            Timebase.Samples = "";
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                if (!g.Settings.Channels[c]) continue;
                var d = State.Latest[c];
                int n = Scope_State.Points(d);
                if (n < 2) continue;
                double dt = (d.X_Data[n - 1] - d.X_Data[0]) / (n - 1);
                Timebase.Samples = n.ToString("N0", CultureInfo.InvariantCulture) + " S   " + Scope_Math.Format(1 / dt, "S/s", 3);
                break;
            }
        }

        // ---------------------------------------------------------------- top bar buttons

        private void Auto_Setup_Click(object sender, RoutedEventArgs e)
        {
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                State.Channels[c].Auto_Pending = true;
                if (State.Latest[c] != null) Auto_Scale(c);
            }
            foreach (var g in Grid_Views) g.Auto_Timebase();
            Refresh_Descriptors();
            Redraw_Grids(0xF);
        }

        private void Clear_Sweeps_Click(object sender, RoutedEventArgs e) => Clear_Sweeps();

        internal void Clear_Sweeps()
        {
            foreach (var p in Parameters) p.Clear();
        }

        private void Run_Stop_Click(object sender, RoutedEventArgs e)
        {
            Running = !Running;
            Stop_Button.Content = Running ? "Stop" : "Run";
            Run_State_Text.Text = Running ? "Waiting" : "Stopped";
            Run_State_Text.Foreground = Scope_Grid_View.Brush_Of(Running ? "#FFFFD34D" : "#FFFF5A5A");
        }

        // ---------------------------------------------------------------- closing

        /// <summary>Nothing is saved on close: stop the timer and drop every waveform, grid and statistic so the memory can be reclaimed.</summary>
        private void Window_Closed(object sender, EventArgs e)
        {
            try
            {
                if (Refresh_Timer != null)
                {
                    Refresh_Timer.Stop();
                    Refresh_Timer.Tick -= Refresh_Tick;
                }
                State.Release();
                Rebuilding = true;
                foreach (var g in Grids.Values) g.Doc.Content = null;
                Grids.Clear();
                Active_Grid_ = null;
                Parameters.Clear();
                Channel_Boxes.Clear();
                if (Measurements_Anchor != null) Measurements_Anchor.Content = null;
                if (Descriptors_Anchor != null) Descriptors_Anchor.Content = null;
                DataContext = null;
            }
            catch (Exception) { }
        }
    }
}
