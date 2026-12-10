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
        private double[] X_Waveform_Values = new double[500];
        private double[] Y_Waveform_Values = new double[0]; // windowed record ("Show FFT Window Data")
        private double[] True_Y_Waveform_Values = new double[500];
        private readonly double[][] X_Slots = { new double[0], new double[0] };
        private readonly double[][] Y_Slots = { new double[0], new double[0] };
        private readonly double[][] Windowed_Slots = { new double[0], new double[0] };
        private int Waveform_Slot;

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

            Waveform_Curve = Waveform_Graph.Plot.AddSignalXY(X_Waveform_Values, True_Y_Waveform_Values, color: System.Drawing.ColorTranslator.FromHtml(Color), label: Label);
            Waveform_Curve.MaxRenderIndex = 0;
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

                        // Two buffer pairs: the graph can keep drawing the previous record while this one is copied
                        Data_Points = CH.Data_Points;
                        Waveform_Slot ^= 1;
                        if (X_Slots[Waveform_Slot].Length != Data_Points)
                        {
                            X_Slots[Waveform_Slot] = new double[Data_Points];
                            Y_Slots[Waveform_Slot] = new double[Data_Points];
                        }
                        System.Array.Copy(CH.X_Data, X_Slots[Waveform_Slot], Data_Points);
                        System.Array.Copy(CH.Y_Data, Y_Slots[Waveform_Slot], Data_Points);
                        X_Waveform_Values = X_Slots[Waveform_Slot];
                        True_Y_Waveform_Values = Y_Slots[Waveform_Slot];
                        Interpolation_isDisabled = false;

                        Waveform_Measurements_Updater();
                        Compute_Spectrum(CH);
                        if (!Show_Oscilloscope_Data)
                        {
                            Update_Windowed_Waveform();
                        }

                        if (Apply_Interpolation)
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
            // One pass for mean, max, min and RMS
            var y = True_Y_Waveform_Values.AsSpan(0, Data_Points);
            double sum = 0, sum_sq = 0, max = double.NegativeInfinity, min = double.PositiveInfinity;
            for (int i = 0; i < y.Length; i++)
            {
                double v = y[i];
                sum += v;
                sum_sq += v * v;
                if (v > max) max = v;
                if (v < min) min = v;
            }
            int n = Math.Max(1, y.Length);
            Wavefrom_Mean = sum / n;
            Wavefrom_MAX = max;
            Wavefrom_MIN = min;
            Wavefrom_PKPK = max - min;
            Wavefrom_RMS = Math.Sqrt(sum_sq / n);
        }

        /// <summary>The record as the FFT saw it: windowed samples, zero outside the part the FFT used.</summary>
        private void Update_Windowed_Waveform()
        {
            if (Windowed_Slots[Waveform_Slot].Length != Data_Points) Windowed_Slots[Waveform_Slot] = new double[Data_Points];
            Y_Waveform_Values = Windowed_Slots[Waveform_Slot];
            var r = Last_Spectrum;
            var w = Spectrum.Window?.Values;
            int first = r.First_Sample, used = r.Samples_Used;
            System.Array.Clear(Y_Waveform_Values);
            for (int i = 0; i < used; i++)
            {
                double v = True_Y_Waveform_Values[first + i];
                Y_Waveform_Values[first + i] = w == null ? v : v * w[i];
            }
        }

        private void FFT_Min_Max_Updater()
        {
            FFT_Max = Magnitude.Max();
            FFT_Min = Magnitude.Min();
        }

        private void Graph_Render()
        {
            FFT_Waveform.MaxRenderIndex = 0;
            FFT_Waveform.Xs = Frequency;
            FFT_Waveform.Ys = Magnitude;
            FFT_Waveform.MaxRenderIndex = Frequency.Length - 1;
            Waveform_Curve.MaxRenderIndex = 0;
            Waveform_Curve.Xs = X_Waveform_Values;
            Waveform_Curve.Ys = Show_Oscilloscope_Data || Y_Waveform_Values.Length != X_Waveform_Values.Length ? True_Y_Waveform_Values : Y_Waveform_Values;
            Waveform_Curve.MaxRenderIndex = X_Waveform_Values.Length - 1;
            if (Calculate_Phase)
            {
                Phase_Waveform.MaxRenderIndex = 0;
                Phase_Waveform.Xs = Frequency;
                Phase_Waveform.Ys = Phase;
                Phase_Waveform.MaxRenderIndex = Frequency.Length - 1;
            }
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
