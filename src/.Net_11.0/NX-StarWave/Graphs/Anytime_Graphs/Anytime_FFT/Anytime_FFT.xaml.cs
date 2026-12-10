using Axis_Scale_Config;
using Interpolations;
using MahApps.Metro.Controls;
using NX_StarWave.Signal_Processing;
using NX_StarWave.Misc;
using System;
using System.Linq;

namespace Anytime_FFT
{
    public partial class FFT : MetroWindow
    {
        //FFT Curve
        private ScottPlot.Plottable.SignalPlotXY FFT_Waveform;

        //Phase Curve
        private ScottPlot.Plottable.SignalPlotXY Phase_Waveform;

        //Spectrum of the record (window, RBW etc. for the information tab)
        private Spectrum_Result Spectrum;
        private int FFT_Bins;

        private double[] Frequency; //Frequency
        private double[] Magnitude; //Magnitude
        private double[] Phase; //Phase

        //Currently selected Y axis units
        private string Y_AXIS_Units;

        private Helpful_Functions Functions = new Helpful_Functions();
        private Axis_Config Axis_Scale_Config = new Axis_Config();

        private double FFT_Max;
        private double FFT_Min;

        private bool show_Peaks_Window_Size_Change = false;

        public FFT(string Title, string Channel_Info, string Channel_Title, string Color,
            double[] X_Waveform_Values, double[] Y_Waveform_Values, int Data_Points,
            double Total_Time, double Start_Time, double Stop_Time, int FFT_Window,
            bool Is_dBV, bool show_Peaks, int Peak_Window_Value, double Peak_Reference, bool show_Phase, bool Is_Phase_Degrees, double Phase_dB_Magnitude_suppression_Value, bool Apply_Interpolation, int Interpolation_Type, int Interpolation_Resample_Factor)
        {
            InitializeComponent();
            try
            {
                show_Peaks_Window_Size_Change = show_Peaks;
                this.Total_Time = Total_Time;
                this.Start_Time = Start_Time;
                this.Stop_Time = Stop_Time;
                this.Data_Points = Data_Points;
                this.Channel_Info = Channel_Info;
                this.Show_Phase = show_Phase;
                Graph_RightClick_Menu();
                Update_Window_Title(Title, Is_dBV);
                // Y is copied: the caller's array can be a live averaging buffer that changes while this runs
                Create_FFT(X_Waveform_Values, Functions.Copy_Array(Y_Waveform_Values, Data_Points), Data_Points, FFT_Window, Is_dBV, show_Phase, Is_Phase_Degrees, Phase_dB_Magnitude_suppression_Value, Total_Time, Start_Time);
                if (Apply_Interpolation && FFT_Bins <= Graph_Shared.Spectrum_View.Interpolation_Limit)
                {
                    double[] X_Local;
                    Waveform_Interpolations Interpolation = new Waveform_Interpolations(Interpolation_Type);
                    if (show_Phase)
                    {
                        (X_Local, Phase) = Interpolation.Interpolation_Results(Frequency, Phase, Interpolation_Resample_Factor, Frequency[0], Frequency[FFT_Bins - 1], FFT_Bins);
                    }
                    (Frequency, Magnitude) = Interpolation.Interpolation_Results(Frequency, Magnitude, Interpolation_Resample_Factor, Frequency[0], Frequency[FFT_Bins - 1], FFT_Bins);
                }
                FFT_Min_Max_Updater();
                Draw_Waveform_Curve(Channel_Title, Color, Is_dBV, show_Phase, Is_Phase_Degrees);
                Information_Tab_Updater(Total_Time, (int)Data_Points, Channel_Info);
                Create_Peaks(show_Peaks, Peak_Window_Value, Peak_Reference);
            }
            catch (Exception Ex)
            {
                Insert_Log(Ex.Message, 1);
                Graph.Plot.AddAnnotation(Ex.Message, -10, -10);
                Graph.Plot.AddText("Failed to create an Anytime FFT, try again.", 5, 0, size: 20, color: System.Drawing.Color.Red);
                Graph.Plot.AxisAuto();
                Graph.Render();
            }
        }

        private void Update_Window_Title(string Title, bool Is_dBV)
        {
            this.Title = Title;
            if (Is_dBV)
            {
                Y_AXIS_Units = "dB";
            }
            else
            {
                Y_AXIS_Units = "V";
            }
        }

        /// <summary>One-shot spectrum of the record (shared NX_StarWave.DSP library, whole record, no zero padding).</summary>
        private void Create_FFT(double[] X_Waveform_Values, double[] Y_Waveform_Values,
            int Data_Points, int FFT_Window, bool Is_dBV, bool show_Phase, bool Is_Phase_Degrees,
            double Phase_dB_Magnitude_suppression_Value, double Total_Time, double Start_Time)
        {
            int n = Math.Min(Data_Points, Math.Min(X_Waveform_Values.Length, Y_Waveform_Values.Length));
            double dt = Total_Time > 0 ? Total_Time / n : (n > 1 ? X_Waveform_Values[1] - X_Waveform_Values[0] : 1);
            var settings = Spectrum_Settings.Default with
            {
                Window = Window_Functions.From_Index(FFT_Window),
                Units = Is_dBV ? Spectrum_Units.dB_rms : Spectrum_Units.Linear_rms,
                Compute_Phase = show_Phase,
                Phase_In_Degrees = Is_Phase_Degrees,
                Phase_Threshold_dB = Phase_dB_Magnitude_suppression_Value,
            };
            Spectrum_Result r = new Spectrum_Processor().Process(Y_Waveform_Values.AsSpan(0, n), dt, Start_Time, settings);
            Spectrum = r;
            FFT_Bins = r.Bins;
            Frequency = r.Frequency;
            Magnitude = r.Magnitude;
            Phase = r.Phase ?? new double[r.Bins];
        }

        private void FFT_Min_Max_Updater()
        {
            FFT_Max = this.Magnitude.Max();
            FFT_Min = this.Magnitude.Min();
        }

        public void Draw_Waveform_Curve(string Label, string Color, bool Is_dBV, bool show_Phase, bool Is_Phase_Degrees)
        {
            if (ControlzEx.Theming.ThemeManager.Current.DetectTheme().BaseColorScheme.Equals("Dark"))
            {
                Graph.Plot.Style(ScottPlot.Style.Black);
                Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
            }
            Axis_Scale_Config.X_Axis_Units = "Hz";
            Graph.Plot.XAxis.TickLabelFormat(Axis_Scale_Config.X_Axis_Time_SI_Prefix_Scale);
            Graph.Plot.YAxis.TickLabelFormat(Axis_Scale_Config.Y_Axis_SI_Prefix_Scale);
            FFT_Waveform = Graph.Plot.AddSignalXY(Frequency, Magnitude, color: System.Drawing.ColorTranslator.FromHtml(Color), label: Label + " FFT");
            FFT_Waveform.MarkerSize = 1;
            Graph.Plot.XAxis.Label("Frequency (Hz)");
            if (Is_dBV)
            {
                Graph.Plot.YAxis.Label("Magnitude (dBV rms)");
                Axis_Scale_Config.Y_Axis_Units = "dB";
            }
            else
            {
                Graph.Plot.YAxis.Label("Magnitude (V rms)");
                Axis_Scale_Config.Y_Axis_Units = "V";
            }

            if (show_Phase)
            {
                Phase_Waveform = Graph.Plot.AddSignalXY(Frequency, Phase, color: System.Drawing.ColorTranslator.FromHtml("#D95319"), label: Label + " Phase");
                Phase_Waveform.MarkerSize = 1;
                Phase_Waveform.YAxisIndex = 1;
                Graph.Plot.YAxis2.Ticks(true);
                if (Is_Phase_Degrees)
                {
                    Graph.Plot.YAxis2.Label("Phase (Degrees)");
                }
                else
                {
                    Graph.Plot.YAxis2.Label("Phase (Radians)");
                }
            }
            new Graph_Shared.Spectrum_View(Graph, FFT_Waveform, Phase_Waveform).Show(Frequency, Magnitude, show_Phase ? Phase : null, true);
            Graph.Render();
        }

        private void Update_Peaks_Label_X_Coordiniates(double X_Coordinates)
        {
            if (Total_Peaks >= 1) { P1_Label.X = X_Coordinates; }
            if (Total_Peaks >= 2) { P2_Label.X = X_Coordinates; }
            if (Total_Peaks >= 3) { P3_Label.X = X_Coordinates; }
            if (Total_Peaks >= 4) { P4_Label.X = X_Coordinates; }
            if (Total_Peaks >= 5) { P5_Label.X = X_Coordinates; }
            if (Total_Peaks >= 6) { P6_Label.X = X_Coordinates; }
            if (Total_Peaks >= 7) { P7_Label.X = X_Coordinates; }
            if (Total_Peaks >= 8) { P8_Label.X = X_Coordinates; }
            if (Total_Peaks >= 9) { P9_Label.X = X_Coordinates; }
            if (Total_Peaks >= 10) { P10_Label.X = X_Coordinates; }
        }
    }
}
