using Axis_Scale_Config;
using MahApps.Metro.Controls;
using NX_StarWave.Misc;
using NX_StarWave.Signal_Processing;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;

namespace Color_Graded_FFT
{
    /// <summary>
    /// Color graded (persistence / "digital phosphor") FFT display, like an oscilloscope's or real-time
    /// spectrum analyzer's persistence spectrum: every acquisition is drawn into a fixed grid of display cells,
    /// the color shows how often the spectrum passed through each cell, and old hits fade with a time constant.
    /// </summary>
    public partial class Color_Graded_FFT_Plotter : MetroWindow
    {
        //Waveform data is initially stored here until it is removed, processed and displayed on the graph window
        public BlockingCollection<Channel_Waveform_Data> Waveform_Data_Queue = new BlockingCollection<Channel_Waveform_Data>();

        //Color Graded FFT
        private Persistence_Plottable FFT_Hitmap;
        private ScottPlot.Plottable.Colorbar FFT_Hitmap_Colorbar;
        private ScottPlot.Plottable.SignalPlotXY Live_Trace;

        private bool Reinitialize_FFT_Hitmap = true;
        private double[] Magnitude = new double[0]; //Magnitude of the latest spectrum
        private double[] Frequency = new double[0]; //Frequency of each bin

        //Persistence engine: hit counts in a fixed Rows x Columns grid, independent of FFT size
        private readonly Persistence_Spectrum Persistence = new Persistence_Spectrum();
        private readonly Fast_Spectrum Spectrum_Calculator = new Fast_Spectrum();
        private int[] FFT_Hitmap_Pixels = new int[0];
        private int[] Palette_ARGB = new int[256];

        //Live trace (latest spectrum drawn on top of the persistence display)
        private double[] Live_Trace_X = new double[] { 0, 1 };
        private double[] Live_Trace_Y = new double[] { 0, 0 };

        //Cached FFT window, rebuilt only when the window type or record length changes
        private double[] Cached_Window;
        private int Cached_Window_Type = -1;
        private int Cached_Window_Length = -1;

        //Rendering: all queued acquisitions are accumulated, the display is redrawn at most ~30 times per second
        private const double Minimum_Render_Interval_s = 1.0 / 30.0;
        private readonly Stopwatch Persistence_Clock = Stopwatch.StartNew();
        private double Last_Decay_Time_s;
        private double Last_Render_Time_s = double.NegativeInfinity;
        private bool Render_Pending;

        //These timers periodically check for any data inserted into Data_Queue, and processs it and insert it into the graph
        private System.Timers.Timer Waveform_Data_Process;

        //Currently selected Y axis units
        private string Y_AXIS_Units = "dB";
        private string Y_AXIS_Units_Custom = "V";
        private string Channel_Title = "";

        private Helpful_Functions Functions = new Helpful_Functions();
        private Axis_Config Axis_Scale_Config = new Axis_Config();

        public Color_Graded_FFT_Plotter(string Title, string Channel_Title, string Color, string Y_AXIS_Units_Custom = "V", Channel_Waveform_Data Initial_Waveform_Data = null)
        {
            InitializeComponent();
            DataContext = this;
            this.Channel_Title = Channel_Title;
            this.Y_AXIS_Units_Custom = Y_AXIS_Units_Custom;
            dB_Select_Menu_Header = "dB" + Y_AXIS_Units_Custom + " rms";
            Linear_Select_Menu_Header = "Linear " + Y_AXIS_Units_Custom + "rms";
            Initialize_FFT_Averaging();
            Graph_RightClick_Menu();
            Update_Window_Title(Title);
            Setup_Interpolation();
            Initialize_Waveform_Curve(Y_AXIS_Units_Custom);
            Initialize_Timers();
            if (Initial_Waveform_Data != null)
            {
                Waveform_Data_Queue.Add(Initial_Waveform_Data);
            }
        }

        private void Update_Window_Title(string Title)
        {
            Window_Title = Title;
        }

        public void Initialize_Waveform_Curve(string Y_AXIS_Units_Custom)
        {
            FFT_Hitmap = new Persistence_Plottable();
            Graph.Plot.Add(FFT_Hitmap);
            Update_Palette();
            FFT_Hitmap_Colorbar = Graph.Plot.AddColorbar(Spectrogram_Heatmap_Process_Config());
            FFT_Hitmap_Colorbar.SetTicks(new double[] { 0, 1 }, new string[] { "Rare", "Frequent" });

            Live_Trace = Graph.Plot.AddSignalXY(Live_Trace_X, Live_Trace_Y, color: System.Drawing.Color.FromArgb(220, 255, 255, 255), label: "Live Trace");
            Live_Trace.MarkerSize = 0;
            Live_Trace.LineWidth = 1;
            Live_Trace.IsVisible = Show_Live_Trace;

            if (ControlzEx.Theming.ThemeManager.Current.DetectTheme().BaseColorScheme.Equals("Dark"))
            {
                Graph.Plot.Style(ScottPlot.Style.Black);
                Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.YAxis2.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));

                FFT_Hitmap_Colorbar.SetStyle(System.Drawing.ColorTranslator.FromHtml("#000000"), System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
            }

            //Oscilloscope look: black screen with a dim graticule showing through empty cells
            Graph.Plot.Style(dataBackground: System.Drawing.Color.Black, grid: System.Drawing.Color.FromArgb(70, 128, 128, 128));

            Axis_Scale_Config.X_Axis_Units = "Hz";
            Axis_Scale_Config.Y_Axis_Units = "dB";
            Graph.Plot.XAxis.Label("Frequency (Hz)");
            Graph.Plot.YAxis.Label("Magnitude (dB" + Y_AXIS_Units_Custom + " rms)");
            Graph.Plot.XAxis.TickLabelFormat(Axis_Scale_Config.X_Axis_Time_SI_Prefix_Scale);
            Graph.Plot.YAxis.TickLabelFormat(Axis_Scale_Config.Y_Axis_SI_Prefix_Scale);

            Graph.Render();
        }

        private void Initialize_Timers()
        {
            Waveform_Data_Process = new System.Timers.Timer(10);
            Waveform_Data_Process.Elapsed += Waveform_Data_Process_Graph;
            Waveform_Data_Process.AutoReset = false;
            Waveform_Data_Process.Enabled = true;
        }

        private void Waveform_Data_Process_Graph(object sender, EventArgs e)
        {
            //Every queued acquisition is drawn into the persistence grid (like a scope, no waveform is skipped);
            //the screen is only redrawn once per pass
            while (Waveform_Data_Queue.Count > 0)
            {
                try
                {
                    Channel_Waveform_Data CH = Waveform_Data_Queue.Take();
                    if (CH.Valid)
                    {
                        Process_Waveform(CH);
                        Render_Pending = true;
                    }
                }
                catch (Exception Ex)
                {
                    Reinitialize_FFT_Hitmap = true;
                    Insert_Log(Ex.Message, 1);
                    Insert_Log("Waveform Data could not be processed.", 1);
                }
            }

            try
            {
                double Now_s = Persistence_Clock.Elapsed.TotalSeconds;

                //Variable persistence: fade in real time, also while no new acquisitions arrive
                if (Decay_Interval_Enable && Persistence.Is_Configured)
                {
                    Persistence.Decay(Now_s - Last_Decay_Time_s, Decay_Interval_Value_s);
                    if (Persistence.Spectra_Count > 0) Render_Pending = true;
                }
                Last_Decay_Time_s = Now_s;

                if (Render_Pending && Persistence.Is_Configured && Now_s - Last_Render_Time_s >= Minimum_Render_Interval_s)
                {
                    //Color the grid and build the bitmap here, off the UI thread
                    Persistence.Fill_Pixels(FFT_Hitmap_Pixels, Palette_ARGB,
                        log_Scale: Log_Intensity_Scale,
                        clip_Min_Hits: Enable_Color_Grade_Clipping ? Color_Grade_Clipping_Min_Value : (double?)null,
                        clip_Max_Hits: Enable_Color_Grade_Clipping ? Color_Grade_Clipping_Max_Value : (double?)null,
                        hide_Below: Allow_Null_FFT_HitMap_Value_below ? Null_FFT_HitMap_Value_below : 0);
                    FFT_Hitmap.Set_Pixels(FFT_Hitmap_Pixels, Persistence.Columns, Persistence.Rows,
                        Persistence.Frequency_Min, Persistence.Frequency_Max, Persistence.Magnitude_Min, Persistence.Magnitude_Max);

                    this.Dispatcher.Invoke(() =>
                    {
                        Graph_Render();
                    }, DispatcherPriority.Normal);

                    Last_Render_Time_s = Now_s;
                    //Keep redrawing while the display is still fading, stop once it is empty
                    Render_Pending = Decay_Interval_Enable && Persistence.Maximum_Hits() > 1e-3;
                    if (!Render_Pending && Decay_Interval_Enable) Persistence.Clear();
                }
            }
            catch (Exception Ex)
            {
                Insert_Log(Ex.Message, 1);
            }

            Waveform_Data_Process.Enabled = true;
        }

        private void Process_Waveform(Channel_Waveform_Data CH)
        {
            (Total_Time, Start_Time, Stop_Time, Channel_Info) = (CH.Total_Time, CH.Start_Time, CH.Stop_Time, CH.Channel_Info);

            if (Data_Points != CH.Data_Points || Magnitude.Length != CH.Data_Points / 2)
            {
                Data_Points = CH.Data_Points;
                FFT_Size = Data_Points / 2;
                Magnitude = new double[Data_Points / 2];
                Frequency = new double[Data_Points / 2];
                SampleRate = 0;
                Reinitialize_FFT_Hitmap = true;
            }

            //Frequency axis only changes when the record length or sample rate changes
            double New_SampleRate = Data_Points / Total_Time;
            if (New_SampleRate != SampleRate || Frequency.Length != Data_Points / 2)
            {
                SampleRate = New_SampleRate;
                if (Frequency.Length != Data_Points / 2) Frequency = new double[Data_Points / 2];
                double Bin_Width = SampleRate / Data_Points;
                for (int i = 0; i < Frequency.Length; i++) Frequency[i] = Bin_Width * i;
                Reinitialize_FFT_Hitmap = true;
            }
            if (Magnitude.Length != Data_Points / 2) Magnitude = new double[Data_Points / 2];

            double[] Window = Get_FFT_Window();
            Spectrum_Calculator.Compute(CH.Y_Data.AsSpan(0, Data_Points), Window, FFT_Window_Gain_Correction, Magnitude);
            if (Magnitude_dBVrms)
            {
                for (int i = 0; i < Magnitude.Length; i++) Magnitude[i] = Spectrum_Scaling.To_dB(Magnitude[i]);
            }

            if (FFT_Average_IsEnabled)
            {
                //Average in linear power (RMS averaging); averaging dB values directly biases noise low
                Spectrum_Scaling.To_Power(Magnitude, Data_Points / 2, Magnitude_dBVrms);
                FFT_Average.Add_Waveform_to_Waveform_2D_Array(Frequency, Magnitude, Data_Points / 2, FFT_Average_Value);
                (double[] Frequency_Average_Waveform, double[] Magnitude_Average_Waveform) = FFT_Average.Averaged_Waveform();
                Array.Copy(Magnitude_Average_Waveform, Magnitude, Data_Points / 2);
                Spectrum_Scaling.From_Power(Magnitude, Data_Points / 2, Magnitude_dBVrms);
            }

            double[] Draw_Frequency = Frequency;
            double[] Draw_Magnitude = Magnitude;
            if (Apply_Interpolation)
            {
                Apply_Selected_Interploation_Data();
                Draw_Frequency = Interpolated_Frequency;
                Draw_Magnitude = Interpolated_Magnitude;
            }
            else
            {
                FFT_Size = Data_Points / 2;
            }

            FFT_Min_Max_Updater(Draw_Magnitude);

            if (Draw_Frequency[Draw_Frequency.Length - 1] != FFT_Maximum_Frequency)
            {
                Reinitialize_FFT_Hitmap = true;
                FFT_Maximum_Frequency = Draw_Frequency[Draw_Frequency.Length - 1];
            }

            if (Reinitialize_FFT_Hitmap)
            {
                Configure_Persistence(Draw_Frequency, Draw_Magnitude);
                Reinitialize_FFT_Hitmap = false;
            }

            Persistence.Add_Spectrum(Draw_Magnitude, Draw_Frequency[0], Draw_Frequency[1] - Draw_Frequency[0]);

            if (Show_Live_Trace)
            {
                if (Live_Trace_Pending_X == null || Live_Trace_Pending_X.Length != Draw_Frequency.Length)
                {
                    Live_Trace_Pending_X = new double[Draw_Frequency.Length];
                    Live_Trace_Pending_Y = new double[Draw_Frequency.Length];
                }
                Array.Copy(Draw_Frequency, Live_Trace_Pending_X, Draw_Frequency.Length);
                Array.Copy(Draw_Magnitude, Live_Trace_Pending_Y, Draw_Magnitude.Length);
            }
        }

        private double[] Live_Trace_Pending_X;
        private double[] Live_Trace_Pending_Y;

        private void Configure_Persistence(double[] Draw_Frequency, double[] Draw_Magnitude)
        {
            double Top, Bottom;
            if (Allow_Custom_FFT_Maximum_Magnitude_Value)
            {
                Top = FFT_Maximum_Magnitude_Value;
            }
            else
            {
                //Leave headroom above the highest peak, rounded to a 10 dB (or nice linear) step
                Top = Magnitude_dBVrms ? Math.Ceiling((FFT_Max + 10) / 10) * 10 : Nice_Ceiling(FFT_Max * 1.2);
                FFT_Maximum_Magnitude_Value = Top;
            }
            if (Allow_Custom_FFT_Minimum_Magnitude_Value)
            {
                Bottom = FFT_Minimum_Magnitude_Value;
            }
            else
            {
                //Robust floor: 1st percentile, so a few exact-zero bins (-400 dB) don't squash the display
                double Floor = Percentile(Draw_Magnitude, 0.01);
                Bottom = Magnitude_dBVrms ? Math.Floor((Floor - 20) / 10) * 10 : 0;
                FFT_Minimum_Magnitude_Value = Bottom;
            }
            if (!(Top > Bottom)) Top = Bottom + (Magnitude_dBVrms ? 10 : 1);

            int Columns = Math.Clamp(Persistence_Columns, 100, 4000);
            int Rows = Math.Clamp(FFT_Maximum_Hitmap_Columns, 50, 1000);
            double Frequency_Max = Draw_Frequency[Draw_Frequency.Length - 1];
            Persistence.Configure(Columns, Rows, Draw_Frequency[0], Frequency_Max > Draw_Frequency[0] ? Frequency_Max : Draw_Frequency[0] + 1, Bottom, Top);

            if (FFT_Hitmap_Pixels.Length != Rows * Columns)
            {
                FFT_Hitmap_Pixels = new int[Rows * Columns];
            }
            Axis_Reset_Pending = true;
        }

        private bool Axis_Reset_Pending;

        private static double Percentile(double[] Values, double Fraction)
        {
            var Sorted = Values.Where(v => !double.IsNaN(v)).ToArray();
            if (Sorted.Length == 0) return 0;
            Array.Sort(Sorted);
            return Sorted[(int)Math.Clamp(Fraction * (Sorted.Length - 1), 0, Sorted.Length - 1)];
        }

        private static double Nice_Ceiling(double Value)
        {
            if (!(Value > 0)) return 1;
            double Step = Math.Pow(10, Math.Floor(Math.Log10(Value)));
            return Math.Ceiling(Value / Step) * Step;
        }

        private double[] Get_FFT_Window()
        {
            if (FFT_Window_Type != Cached_Window_Type || Data_Points != Cached_Window_Length)
            {
                (bool isWindow, double[] Window_data) = FFT_Window_Array_Generate();
                Cached_Window = isWindow ? Window_data : null;
                FFT_Window_Gain_Correction = isWindow ? Window_data.Length / Window_data.Sum() : 1;
                Cached_Window_Type = FFT_Window_Type;
                Cached_Window_Length = Data_Points;
            }
            return Cached_Window;
        }

        private void FFT_Min_Max_Updater(double[] Values)
        {
            double Max = double.NegativeInfinity, Min = double.PositiveInfinity;
            foreach (double v in Values)
            {
                if (v > Max) Max = v;
                if (v < Min) Min = v;
            }
            FFT_Max = Max;
            FFT_Min = Min;
        }

        private void Update_Color_Graded_FFT_Plot()
        {
            Live_Trace.IsVisible = Show_Live_Trace && Live_Trace_Pending_X != null;
            if (Live_Trace.IsVisible && Live_Trace_Pending_X.Length >= 2)
            {
                if (Live_Trace_X.Length != Live_Trace_Pending_X.Length)
                {
                    Live_Trace_X = new double[Live_Trace_Pending_X.Length];
                    Live_Trace_Y = new double[Live_Trace_Pending_X.Length];
                }
                Array.Copy(Live_Trace_Pending_X, Live_Trace_X, Live_Trace_X.Length);
                Array.Copy(Live_Trace_Pending_Y, Live_Trace_Y, Live_Trace_Y.Length);
                Live_Trace.MaxRenderIndex = 0;
                Live_Trace.Xs = Live_Trace_X;
                Live_Trace.Ys = Live_Trace_Y;
                Live_Trace.MaxRenderIndex = Live_Trace_X.Length - 1;
            }
        }

        private void Graph_Render()
        {
            Update_Color_Graded_FFT_Plot();
            Information_Tab_Updater();
            if (Auto_Axis_Enable.IsChecked || Axis_Reset_Pending)
            {
                Graph.Plot.SetAxisLimits(Persistence.Frequency_Min, Persistence.Frequency_Max, Persistence.Magnitude_Min, Persistence.Magnitude_Max);
                Axis_Reset_Pending = false;
            }
            Graph.Render();
        }
    }
}
