using FFT_Shared;
using Graph_Shared;
using AvalonDock;
using Axis_Scale_Config;
using MahApps.Metro.Controls;
using NX_StarWave.Misc;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Windows.Threading;

namespace FFT_Waveform
{
    public partial class FFT_Waveform_Plotter : MetroWindow
    {
        //Waveform data is initially stored here unit it is removed, processed and displayed on the graph window
        public BlockingCollection<Channel_Waveform_Data> Waveform_Data_Queue = new BlockingCollection<Channel_Waveform_Data>();

        //FFT Curve
        private ScottPlot.Plottable.SignalPlotXY FFT_Waveform;

        //Waveform Curve
        private ScottPlot.Plottable.SignalPlotXY Waveform_Curve;

        //Phase Curve
        private ScottPlot.Plottable.SignalPlotXY Phase_Waveform;

        //Waveform Curve Initial X,Y Array
        // The record's own arrays (shared read-only with the other windows: never copied, a 500M-point record is 8 GB)
        private double[] X_Waveform_Values = new double[500];
        private double[] True_Y_Waveform_Values = new double[500];

        // Draws the record (min/max envelope above 1M samples, optionally times the FFT window)
        private Waveform_View Waveform_Display;

        private double[] Magnitude = new double[500]; //Magnitude
        private double[] Frequency = new double[500]; //Frequency
        private double[] Phase = new double[500]; //Phase

        //These timers periodically check for any data inserted into Data_Queue, and processs it and insert it into the graph
        private System.Timers.Timer Waveform_Data_Process;

        private Helpful_Functions Functions = new Helpful_Functions();
        private Axis_Config Axis_Scale_Config = new Axis_Config();

        //Currently selected Y axis units
        private string Y_AXIS_Units = "dB";
        private string Channel_Title = "";

        public FFT_Waveform_Plotter(string Title, string Channel_Title, string Color)
        {
            InitializeComponent();
            DataContext = this;
            this.Channel_Title = Channel_Title;
            Initialize_FFT_Menus();
            Graph_RightClick_Menu();
            Initialize_Waveform_Curve(Channel_Title, Color);
            Initialize_Plottable_Peaks();
            Update_Window_Title(Title);
            Initialize_Timers();
            Setup_Interpolation();
        }

        private void Update_Window_Title(string Title)
        {
            Window_Title = Title;
        }

        public void Initialize_Waveform_Curve(string Label, string Color)
        {
            if (ControlzEx.Theming.ThemeManager.Current.DetectTheme().BaseColorScheme.Equals("Dark"))
            {
                Graph.Plot.Style(ScottPlot.Style.Black);
                Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.YAxis2.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));

                Waveform_Graph.Plot.Style(ScottPlot.Style.Black);
                Waveform_Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Waveform_Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
            }
            Axis_Scale_Config.X_Axis_Units = "Hz";
            Axis_Scale_Config.Y_Axis_Units = "dB";
            Graph.Plot.XAxis.TickLabelFormat(Axis_Scale_Config.X_Axis_Time_SI_Prefix_Scale);
            Graph.Plot.YAxis.TickLabelFormat(Axis_Scale_Config.Y_Axis_SI_Prefix_Scale);
            FFT_Waveform = Graph.Plot.AddSignalXY(Frequency, Magnitude, color: System.Drawing.ColorTranslator.FromHtml(Color), label: Label + " FFT");
            FFT_Waveform.MarkerSize = 1;
            FFT_Waveform.MaxRenderIndex = 0;
            Graph.Plot.XAxis.Label("Frequency (Hz)");
            Graph.Plot.YAxis.Label("Magnitude (dBV rms)");

            Phase_Waveform = Graph.Plot.AddSignalXY(Frequency, Phase, color: System.Drawing.ColorTranslator.FromHtml("#D95319"), label: Label + " Phase");
            Phase_Waveform.MarkerSize = 1;
            Phase_Waveform.MaxRenderIndex = 0;
            Phase_Waveform.YAxisIndex = 1;
            Graph.Plot.YAxis2.Ticks(false);
            Phase_Waveform.IsVisible = false;
            FFT_View = new Spectrum_View(Graph, FFT_Waveform, Phase_Waveform);

            Waveform_Curve = Waveform_Graph.Plot.AddSignalXY(X_Waveform_Values, True_Y_Waveform_Values, color: System.Drawing.ColorTranslator.FromHtml(Color), label: Label);
            Waveform_Curve.MaxRenderIndex = 0;
            Waveform_Display = new Waveform_View(Waveform_Graph, Waveform_Curve);
            Waveform_Graph.Plot.XAxis.Label("Time (s)");
            Waveform_Graph.Plot.YAxis.Label("Voltage (V)");
            Graph.Render();
            Waveform_Graph.Render();
        }

        private void Initialize_Timers()
        {
            Waveform_Data_Process = new System.Timers.Timer(100);
            Waveform_Data_Process.Elapsed += Waveform_Data_Process_Graph;
            Waveform_Data_Process.AutoReset = false;
            Waveform_Data_Process.Enabled = true;
        }

        private void Waveform_Data_Process_Graph(object sender, EventArgs e)
        {
            while (Waveform_Data_Queue.Count > 0)
            {
                try
                {
                    Channel_Waveform_Data CH = Waveform_Data_Queue.Take();
                    if (CH.Valid)
                    {
                        (Total_Time, Start_Time, Stop_Time, Channel_Info) = (CH.Total_Time, CH.Start_Time, CH.Stop_Time, CH.Channel_Info);

                        Data_Points = Math.Min(CH.Data_Points, Math.Min(CH.X_Data.Length, CH.Y_Data.Length));
                        X_Waveform_Values = CH.X_Data;
                        True_Y_Waveform_Values = CH.Y_Data;
                        Interpolation_isDisabled = false;

                        Waveform_Measurements_Updater();
                        Compute_Spectrum(CH);

                        if (Apply_Interpolation && FFT_Bins <= Spectrum_View.Interpolation_Limit)
                        {
                            Apply_Selected_Interploation_Data();
                            FFT_Min_Max_Updater();
                        }

                        if (Show_Peak_Feature)
                        {
                            Peak_Finder();
                        }

                        if (Gated_HighestPoints_IsEnabled)
                        {
                            Create_Gated_HighestPoints_Array(Frequency, Magnitude, FFT_Size);
                        }

                        if (Gated_Peaks_IsEnabled)
                        {
                            Create_Gated_Peaks_Array(Frequency, Magnitude, FFT_Size);
                        }

                        this.Dispatcher.Invoke(() =>
                        {
                            Graph_Render();
                        }, DispatcherPriority.Normal);

                    }
                }
                catch (Exception Ex)
                {
                    Insert_Log(Ex.Message, 1);
                    Insert_Log("Waveform Data could not be processed.", 1);
                }
            }
            Waveform_Data_Process.Enabled = true;
        }

        private void Waveform_Measurements_Updater()
        {
            // One pass for mean, max, min and RMS, in parallel blocks for long records
            double[] y = True_Y_Waveform_Values;
            int n = Data_Points;
            const int Block = 1 << 20;
            int blocks = Math.Max(1, (n + Block - 1) / Block);
            var sums = new (double sum, double sum_sq, double max, double min)[blocks];
            void Pass(int b)
            {
                int a = b * Block, end = Math.Min(n, a + Block);
                double sum = 0, sum_sq = 0, max = double.NegativeInfinity, min = double.PositiveInfinity;
                for (int i = a; i < end; i++)
                {
                    double v = y[i];
                    sum += v;
                    sum_sq += v * v;
                    if (v > max) max = v;
                    if (v < min) min = v;
                }
                sums[b] = (sum, sum_sq, max, min);
            }
            if (blocks == 1) Pass(0);
            else System.Threading.Tasks.Parallel.For(0, blocks, Pass);
            double total = 0, total_sq = 0, all_max = double.NegativeInfinity, all_min = double.PositiveInfinity;
            foreach (var t in sums)
            {
                total += t.sum; total_sq += t.sum_sq;
                if (t.max > all_max) all_max = t.max;
                if (t.min < all_min) all_min = t.min;
            }
            int count = Math.Max(1, n);
            Wavefrom_Mean = total / count;
            Wavefrom_MAX = all_max;
            Wavefrom_MIN = all_min;
            Wavefrom_PKPK = all_max - all_min;
            Wavefrom_RMS = Math.Sqrt(total_sq / count);
        }

        private void FFT_Min_Max_Updater()
        {
            FFT_Max = Magnitude.Max();
            FFT_Min = Magnitude.Min();
        }

        private void Graph_Render()
        {
            FFT_View.Show(Frequency, Magnitude, Calculate_Phase ? Phase : null, Auto_Axis_Enable.IsChecked);
            // "Show FFT Window Data": the samples the FFT used, times the window (zero elsewhere)
            bool windowed = !Show_Oscilloscope_Data && Last_Spectrum != null && Spectrum.Window != null;
            Waveform_Display.Show(X_Waveform_Values, True_Y_Waveform_Values, Data_Points, Waveform_Auto_Axis,
                windowed ? Spectrum.Window : null, windowed ? Last_Spectrum.First_Sample : 0);
            Information_Tab_Updater();
            if (Show_Peak_Feature)
            {
                Update_Plottable_Peaks();
            }
            if (Auto_Axis_Enable.IsChecked)
            {
                Graph.Plot.AxisAuto();
            }
            if (Waveform_Auto_Axis)
            {
                Waveform_Graph.Plot.AxisAuto();
            }
            Waveform_Graph.Render();
            Graph.Render();
        }

        private void Manual_Graph_Render()
        {
            try
            {
                Graph.Refresh();
            }
            catch (Exception)
            {

            }
        }
    }
}
