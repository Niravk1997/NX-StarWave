using AvalonDock;
using Axis_Scale_Config;
using MahApps.Metro.Controls;
using NX_StarWave.Misc;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Windows.Threading;

namespace FFT
{
    public partial class FFT_Plotter : MetroWindow
    {
        //Waveform data is initially stored here unit it is removed, processed and displayed on the graph window
        public BlockingCollection<Channel_Waveform_Data> Waveform_Data_Queue = new BlockingCollection<Channel_Waveform_Data>();

        //FFT Curve
        private ScottPlot.Plottable.SignalPlotXY FFT_Waveform;

        //Phase Curve
        private ScottPlot.Plottable.SignalPlotXY Phase_Waveform;

        private double[] Magnitude = new double[500]; //Magnitude
        private double[] Frequency = new double[500]; //Frequency
        private double[] Phase = new double[500]; //Phase

        //These timers periodically check for any data inserted into Data_Queue, and processs it and insert it into the graph
        private System.Timers.Timer Waveform_Data_Process;

        //Currently selected Y axis units
        private string Y_AXIS_Units = "dB";
        private string Y_AXIS_Units_Custom = "V";
        private string Channel_Title = "";

        private Helpful_Functions Functions = new Helpful_Functions();
        private Axis_Config Axis_Scale_Config = new Axis_Config();

        public FFT_Plotter(string Title, string Channel_Title, string Color, string Y_AXIS_Units_Custom = "V", Channel_Waveform_Data Initial_Waveform_Data = null)
        {
            InitializeComponent();
            DataContext = this;
            this.Channel_Title = Channel_Title;
            this.Y_AXIS_Units_Custom = Y_AXIS_Units_Custom;
            dB_Select_Menu_Header = "dB" + Y_AXIS_Units_Custom + " rms";
            Linear_Select_Menu_Header = "Linear " + Y_AXIS_Units_Custom + "rms";
            Initialize_FFT_Menus();
            Graph_RightClick_Menu();
            Initialize_Waveform_Curve(Channel_Title, Color, Y_AXIS_Units_Custom);
            Initialize_Plottable_Peaks();
            Update_Window_Title(Title);
            Setup_Interpolation();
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

        public void Initialize_Waveform_Curve(string Label, string Color, string Y_AXIS_Units_Custom)
        {
            if (ControlzEx.Theming.ThemeManager.Current.DetectTheme().BaseColorScheme.Equals("Dark"))
            {
                Graph.Plot.Style(ScottPlot.Style.Black);
                Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.YAxis2.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
            }
            Axis_Scale_Config.X_Axis_Units = "Hz";
            Axis_Scale_Config.Y_Axis_Units = "dB";
            Graph.Plot.XAxis.TickLabelFormat(Axis_Scale_Config.X_Axis_Time_SI_Prefix_Scale);
            Graph.Plot.YAxis.TickLabelFormat(Axis_Scale_Config.Y_Axis_SI_Prefix_Scale);
            FFT_Waveform = Graph.Plot.AddSignalXY(Frequency, Magnitude, color: System.Drawing.ColorTranslator.FromHtml(Color), label: Label + " FFT");
            FFT_Waveform.MarkerSize = 1;
            FFT_Waveform.MaxRenderIndex = 0;
            Graph.Plot.XAxis.Label("Frequency (Hz)");
            Graph.Plot.YAxis.Label("Magnitude (dB" + Y_AXIS_Units_Custom + " rms)");

            Phase_Waveform = Graph.Plot.AddSignalXY(Frequency, Phase, color: System.Drawing.ColorTranslator.FromHtml("#D95319"), label: Label + " Phase");
            Phase_Waveform.MarkerSize = 1;
            Phase_Waveform.MaxRenderIndex = 0;
            Phase_Waveform.YAxisIndex = 1;
            Graph.Plot.YAxis2.Ticks(false);
            Phase_Waveform.IsVisible = false;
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
                    if (CH.Valid)
                    {
                        (Total_Time, Start_Time, Stop_Time, Channel_Info) = (CH.Total_Time, CH.Start_Time, CH.Stop_Time, CH.Channel_Info);

                        Data_Points = CH.Data_Points;
                        Interpolation_isDisabled = false;

                        Compute_Spectrum(CH);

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

        private void FFT_Min_Max_Updater()
        {
            FFT_Max = Magnitude.Max();
            FFT_Min = Magnitude.Min();
        }

        private void Update_FFT_Plot()
        {
            FFT_Waveform.MaxRenderIndex = 0;
            FFT_Waveform.Xs = Frequency;
            FFT_Waveform.Ys = Magnitude;
            FFT_Waveform.MaxRenderIndex = Frequency.Length - 1;
            if (Calculate_Phase)
            {
                Phase_Waveform.MaxRenderIndex = 0;
                Phase_Waveform.Xs = Frequency;
                Phase_Waveform.Ys = Phase;
                Phase_Waveform.MaxRenderIndex = Frequency.Length - 1;
            }
        }

        private void Graph_Render()
        {
            Update_FFT_Plot();
            Information_Tab_Updater();
            if (Show_Peak_Feature)
            {
                Update_Plottable_Peaks();
            }
            if (Auto_Axis_Enable.IsChecked)
            {
                Graph.Plot.AxisAuto();
            }
            Graph.Render();

            if (Zoom_Control_Window_IsEnabled)
            {
                Zoom_Waveform_Curve.MaxRenderIndex = 0;
                Zoom_Waveform_Curve.Xs = Frequency;
                Zoom_Waveform_Curve.Ys = Magnitude;
                Zoom_Waveform_Curve.MaxRenderIndex = Frequency.Length - 1;

                Zoom_Control_Plot.Plot.AxisAuto();
                Zoom_Control_Plot.Refresh();
            }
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
