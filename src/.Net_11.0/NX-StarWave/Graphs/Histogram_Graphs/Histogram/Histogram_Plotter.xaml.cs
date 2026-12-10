using Axis_Scale_Config;
using MahApps.Metro.Controls;
using NX_StarWave.Misc;
using NX_StarWave.Signal_Processing;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Threading;

namespace Histogram
{
    public partial class Histogram_Plotter : MetroWindow
    {
        //Waveform data is initially stored here unit it is removed, processed and displayed on the graph window
        public BlockingCollection<Channel_Waveform_Data> Waveform_Data_Queue = new BlockingCollection<Channel_Waveform_Data>();

        private double[] X_Waveform_Values = new double[500];
        private double[] Y_Waveform_Values = new double[500];

        //Waveform Curve
        private ScottPlot.Plottable.BarPlot Histogram;
        // Counts in bins (exact per record; continuous mode keeps 8 MB of fine bins, never the samples)
        private readonly Waveform_Histogram Histogram_Counter = new Waveform_Histogram();

        //Histogram Values
        private double[] values;
        private double[] positions;
        private double[] Bar_Zeros = new double[0];
        private bool Continuous_Histogram = false;
        private bool Clear_Continuous_Histogram = false;

        private string Y_AXIS_Units = "V";
        private string Y_AXIS_Title = "Voltage (V)";

        //These timers periodically check for any data inserted into Data_Queue, and processs it and insert it into the graph
        private System.Timers.Timer Waveform_Data_Process;

        private Helpful_Functions Functions = new Helpful_Functions();
        private Axis_Config Axis_Scale_Config = new Axis_Config();

        public Histogram_Plotter(string Title, string Channel_Title, string Color, string Y_AXIS_Units = "V", string Y_AXIS_Title = "Voltage (V)", Channel_Waveform_Data Initial_Waveform_Data = null, int Bucket_Count = 0)
        {
            InitializeComponent();
            DataContext = this;
            this.Y_AXIS_Units = Y_AXIS_Units;
            this.Y_AXIS_Title = Y_AXIS_Title;
            Graph_RightClick_Menu();
            Initialize_Waveform_Curve(Channel_Title, Color);
            Update_Window_Title(Title);

            if (Bucket_Count > 0)
            {
                Total_Bucket_Count = Bucket_Count;
            }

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

        public void Initialize_Waveform_Curve(string Label, string Color)
        {
            if (ControlzEx.Theming.ThemeManager.Current.DetectTheme().BaseColorScheme.Equals("Dark"))
            {
                Graph.Plot.Style(ScottPlot.Style.Black);
                Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
            }

            Axis_Scale_Config.Y_Axis_Units = Y_AXIS_Units;
            Graph.Plot.XAxis.TickLabelFormat(Axis_Scale_Config.Y_Axis_SI_Prefix_Scale);

            Histogram = Graph.Plot.AddBar(Y_Waveform_Values, color: System.Drawing.ColorTranslator.FromHtml(Color));
            Histogram.BorderLineWidth = 0;
            Histogram.BorderColor = System.Drawing.Color.Transparent;
            Histogram.ValueFormatter = x => Histogram_Value_above_Bars_Format(x);

            Graph.Plot.XAxis.Label(Y_AXIS_Title);
            Graph.Plot.YAxis.Label("Count #");
            Graph.Render();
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
                    // One record at a time: only the newest is shown, skip the ones that queued up behind it
                    // (in continuous mode every record counts, so none are skipped)
                    if (!Continuous_Histogram)
                    {
                        while (Waveform_Data_Queue.TryTake(out var Newer)) if (Newer.Valid) CH = Newer;
                    }
                    if (CH.Valid)
                    {
                        (Total_Time, Start_Time, Stop_Time, Channel_Info) = (CH.Total_Time, CH.Start_Time, CH.Stop_Time, CH.Channel_Info);

                        // Only Y is needed, and it is read in place (no copy)
                        Data_Points = Math.Min(CH.Data_Points, CH.Y_Data.Length);
                        X_Waveform_Values = CH.X_Data;
                        Y_Waveform_Values = CH.Y_Data;

                        if (Clear_Continuous_Histogram)
                        {
                            Clear_Continuous_Histogram = false;
                            Histogram_Counter.Reset();
                        }

                        if (Continuous_Histogram)
                        {
                            Histogram_Counter.Accumulate(Y_Waveform_Values, Data_Points, Total_Bucket_Count);
                        }
                        else
                        {
                            if (Histogram_Counter.Records > 0) Histogram_Counter.Release();
                            Histogram_Counter.Compute(Y_Waveform_Values, Data_Points, Total_Bucket_Count);
                        }
                        Histogram_Create();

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

        private void Histogram_Create()
        {
            values = Histogram_Counter.Counts;
            positions = Histogram_Counter.Lower_Bounds;
            Bucket_Count = Histogram_Counter.Buckets;
            Data_Count = Histogram_Counter.Data_Count;
            LowerBound = Histogram_Counter.Lower;
            UpperBound = Histogram_Counter.Upper;
        }

        private void Graph_Render()
        {
            Histogram_Updater();
            Information_Tab_Updater();
            Graph.Render();
        }

        private void Histogram_Updater()
        {
            Histogram.Values = values;
            Histogram.Positions = positions;
            if (Bar_Zeros.Length != values.Length) Bar_Zeros = new double[values.Length]; // never written: shared by both
            Histogram.ValueErrors = Bar_Zeros;
            Histogram.ValueOffsets = Bar_Zeros;
            double Width = Histogram_Counter.Width;
            Histogram.PositionOffset = double.IsFinite(Width / 2) ? Width / 2 : 0;
            if (Width > 0.000000000001)
            {
                Histogram.BarWidth = Width;
            }
            else
            {
                Histogram.BarWidth = 0.01;
            }
            if (AutoAxis.IsChecked == true)
            {
                Graph.Plot.AxisAuto();
            }
            Graph.Refresh();
        }

        private void Continuous_Option_Click(object sender, RoutedEventArgs e)
        {
            if (Continuous_Option.IsChecked)
            {
                Continuous_Histogram = true;
            }
            else
            {
                Continuous_Histogram = false;
                Clear_Continuous_Histogram = true;
            }
        }

        private void Reset_Continuous_Click(object sender, RoutedEventArgs e)
        {
            Clear_Continuous_Histogram = true;
        }
    }
}
