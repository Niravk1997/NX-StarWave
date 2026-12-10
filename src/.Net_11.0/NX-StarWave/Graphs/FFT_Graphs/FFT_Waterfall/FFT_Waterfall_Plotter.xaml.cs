using AvalonDock;
using Axis_Scale_Config;
using MahApps.Metro.Controls;
using NX_StarWave.Misc;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Windows.Threading;

namespace FFT_Waterfall
{
    public partial class FFT_Waterfall_Plotter : MetroWindow
    {
        //Waveform data is initially stored here unit it is removed, processed and displayed on the graph window
        public BlockingCollection<Channel_Waveform_Data> Waveform_Data_Queue = new BlockingCollection<Channel_Waveform_Data>();

        //FFT Curve
        private ScottPlot.Plottable.SignalPlotXY FFT_Waveform;

        //Phase Curve
        private ScottPlot.Plottable.SignalPlotXY Phase_Waveform;

        //Spectrogram
        private ScottPlot.Plottable.Heatmap Waterfall_Heatmap;
        private ScottPlot.Plottable.Colorbar Waterfall_Colorbar;

        private bool FFT_Size_Changed = false;
        private double[] Magnitude = new double[500]; //Magnitude
        private double[] Frequency = new double[500]; //Frequency
        private double[] Phase = new double[500]; //Phase

        //Spectrogram Data Array
        private readonly int Waterfall_History = 99;
        private double?[,] Waterfall_Buffer;

        // Waterfall width cap: a 1M-point record has 500k bins, and 100 rows of double? at full width would take 800 MB
        private const int Waterfall_Max_Columns = 4096;
        private int Waterfall_Columns => Waterfall_Buffer?.GetLength(1) ?? 1;

        //These timers periodically check for any data inserted into Data_Queue, and processs it and insert it into the graph
        private System.Timers.Timer Waveform_Data_Process;

        //Currently selected Y axis units
        private string Y_AXIS_Units = "dB";
        private string Y_AXIS_Units_Custom = "V";
        private string Channel_Title = "";

        private Helpful_Functions Functions = new Helpful_Functions();
        private Axis_Config Axis_Scale_Config = new Axis_Config();

        public FFT_Waterfall_Plotter(string Title, string Channel_Title, string Color, string Y_AXIS_Units_Custom = "V")
        {
            InitializeComponent();
            DataContext = this;
            this.Channel_Title = Channel_Title;
            this.Y_AXIS_Units_Custom = Y_AXIS_Units_Custom;
            dB_Select_Menu_Header = "dB" + Y_AXIS_Units_Custom + " rms";
            Linear_Select_Menu_Header = "Linear " + Y_AXIS_Units_Custom + "rms";
            Initialize_Arrays(FFT_Size);
            Initialize_FFT_Menus();
            Graph_RightClick_Menu();
            Initialize_Waveform_Curve(Channel_Title, Color, Y_AXIS_Units_Custom);
            Initialize_Plottable_Peaks();
            Update_Window_Title(Title);
            Setup_Interpolation();
            Initialize_Timers();
        }

        private void Update_Window_Title(string Title)
        {
            Window_Title = Title;
        }

        public void Initialize_Waveform_Curve(string Label, string Color, string Y_AXIS_Units_Custom)
        {
            Axis_Scale_Config.X_Axis_Units = "Hz";
            Axis_Scale_Config.Y_Axis_Units = "dB";
            Graph.Plot.XAxis.TickLabelFormat(Axis_Scale_Config.X_Axis_Time_SI_Prefix_Scale);
            Graph.Plot.YAxis2.TickLabelFormat(Axis_Scale_Config.Y_Axis_SI_Prefix_Scale);
            Graph.Plot.YAxis2.Ticks(true);
            Graph.Plot.AxisAuto(0);
            FFT_Waveform = Graph.Plot.AddSignalXY(Frequency, Magnitude, color: System.Drawing.ColorTranslator.FromHtml(Color), label: Label + " FFT");
            FFT_Waveform.MarkerSize = 1;
            FFT_Waveform.MaxRenderIndex = 0;
            FFT_Waveform.YAxisIndex = 1;
            Graph.Plot.XAxis.Label("Frequency (Hz)");
            Graph.Plot.YAxis2.Label("Magnitude (dB" + Y_AXIS_Units_Custom + " rms)");

            Phase_Waveform = Graph.Plot.AddSignalXY(Frequency, Phase, color: System.Drawing.ColorTranslator.FromHtml("#D95319"), label: Label + " Phase");
            Phase_Waveform.MarkerSize = 1;
            Phase_Waveform.MaxRenderIndex = 0;
            Graph.Plot.YAxis.Ticks(false);
            Phase_Waveform.IsVisible = false;

            Graph.Plot.Layout(left: 0, right: 100, bottom: 0, top: 0, padding: 0);

            Waterfall_Heatmap = Waterfall.Plot.AddHeatmap(Waterfall_Buffer, ScottPlot.Drawing.Colormap.Plasma, false);
            Waterfall_Colorbar = Waterfall.Plot.AddColorbar(Waterfall_Heatmap);
            Waterfall.Plot.AxisAuto(0, 0);
            Waterfall.Plot.XAxis.Ticks(false);
            Waterfall.Plot.YAxis.Ticks(false);
            Waterfall.Plot.XAxis.Grid(false);
            Waterfall.Plot.YAxis.Grid(false);
            Waterfall.Plot.Layout(left: 0, bottom: 0, padding: 0);

            if (ControlzEx.Theming.ThemeManager.Current.DetectTheme().BaseColorScheme.Equals("Dark"))
            {
                Graph.Plot.Style(ScottPlot.Style.Black);
                Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.YAxis2.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));

                Waterfall.Plot.Style(ScottPlot.Style.Black);
                Waterfall_Colorbar.SetStyle(System.Drawing.ColorTranslator.FromHtml("#000000"), System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
            }

            Graph.Render();
            Waterfall.Render();
        }

        private void Initialize_Timers()
        {
            Waveform_Data_Process = new System.Timers.Timer(100);
            Waveform_Data_Process.Elapsed += Waveform_Data_Process_Graph;
            Waveform_Data_Process.AutoReset = false;
            Waveform_Data_Process.Enabled = true;
        }

        private void Initialize_Arrays(int Length)
        {
            Waterfall_Buffer = new double?[(Waterfall_History + 1), Length];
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

                        // New FFT length or interpolation factor: restart the waterfall with the new width
                        int columns = Math.Min(Magnitude.Length, Waterfall_Max_Columns);
                        if (Waterfall_Buffer == null || Waterfall_Buffer.GetLength(1) != columns)
                        {
                            Initialize_Arrays(columns);
                            FFT_Size_Changed = true;
                        }
                        FFT_Size = Magnitude.Length;

                        Update_Waterfall_Data(Magnitude);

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

        private void Update_Waterfall_Data(double[] Current_FFT_Data)
        {
            // Scroll one row (a single block move of the whole history) and write the newest spectrum in the last row
            int width = Waterfall_Buffer.GetLength(1);
            Array.Copy(Waterfall_Buffer, width, Waterfall_Buffer, 0, Waterfall_History * width);
            int last = Waterfall_History;
            int n = Current_FFT_Data.Length;
            if (n <= width)
            {
                for (int y = 0; y < n; y++) Waterfall_Buffer[last, y] = Current_FFT_Data[y];
                return;
            }
            // More bins than columns: each column shows the highest bin it covers (a narrow tone never disappears)
            for (int c = 0; c < width; c++)
            {
                int b0 = (int)((long)n * c / width), b1 = (int)((long)n * (c + 1) / width);
                double max = Current_FFT_Data[b0];
                for (int y = b0 + 1; y < b1; y++) if (Current_FFT_Data[y] > max) max = Current_FFT_Data[y];
                Waterfall_Buffer[last, c] = max;
            }
        }

        private void Update_Spectrogram_Plot()
        {
            if (AutoScale_HeatMap_ColorScale)
            {
                Waterfall_Heatmap.Update(Waterfall_Buffer, colormap: Spectrogram_Heatmap_Process_Config());
            }
            else
            {
                Waterfall_Heatmap.Update(Waterfall_Buffer, colormap: Spectrogram_Heatmap_Process_Config(), Minimum_HeatMap_ColorScale, Maximum_HeatMap_ColorScale);
            }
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
            Update_Spectrogram_Plot();
            Information_Tab_Updater();
            if (Show_Peak_Feature)
            {
                Update_Plottable_Peaks();
            }
            if (Auto_Axis_Enable.IsChecked)
            {
                Graph.Plot.AxisAuto();
            }
            if (FFT_Size_Changed)
            {
                Graph.Plot.AxisAuto();
                Waterfall.Plot.AxisAuto(0, 0);
                FFT_Size_Changed = false;
            }
            Graph.Render();
            Waterfall.Render();
        }

        private void Manual_Graph_Render()
        {
            try
            {
                Graph.Refresh();
                Waterfall.Refresh();
            }
            catch (Exception)
            {

            }
        }
    }
}
