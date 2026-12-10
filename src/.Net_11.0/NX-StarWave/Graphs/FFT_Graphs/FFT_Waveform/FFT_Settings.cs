using FFT_Shared;
using Graph_Shared;
using MahApps.Metro.Controls;
using NX_StarWave.Signal_Processing;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Windows;

namespace FFT_Waveform
{
    public partial class FFT_Waveform_Plotter : MetroWindow
    {
        //Select whether to show oscilloscope's Voltage data or fft window data
        private bool Show_Oscilloscope_Data = true;

        private void Show_FFT_Waveform_Click(object sender, RoutedEventArgs e)
        {
            if (Show_FFT_Option.IsChecked)
            {
                FFT_Waveform.IsVisible = true;
                Graph.Render();
            }
            else
            {
                FFT_Waveform.IsVisible = false;
                Graph.Render();
            }
        }

        private void Y_AXIS_dbV_Click(object sender, RoutedEventArgs e)
        {
            Set_Spectrum_Options(Spectrum_Options with { Units = Spectrum_Units.dB_rms });
            Y_AXIS_dbV.IsChecked = true;
            Y_AXIS_V.IsChecked = false;
            Y_AXIS_Units = "dB";
            Axis_Scale_Config.Y_Axis_Units = "dB";
            Set_Gated_Highest_Points_Units("dB");
            Set_Gated_Peaks_Units("dB");
            Graph.Plot.YAxis.Label("Magnitude (dBV rms)");
        }

        private void Y_AXIS_V_Click(object sender, RoutedEventArgs e)
        {
            Set_Spectrum_Options(Spectrum_Options with { Units = Spectrum_Units.Linear_rms });
            Y_AXIS_dbV.IsChecked = false;
            Y_AXIS_V.IsChecked = true;
            Y_AXIS_Units = "V";
            Axis_Scale_Config.Y_Axis_Units = "V";
            Set_Gated_Highest_Points_Units("V");
            Set_Gated_Peaks_Units("V");
            Graph.Plot.YAxis.Label("Magnitude (Linear Vrms)");
        }

        private void Waveform_Show_Oscilloscope_Data_Click(object sender, RoutedEventArgs e)
        {
            Show_Oscilloscope_Data = true;
            Waveform_Show_Oscilloscope_Data.IsChecked = true;
            Waveform_Show_FFT_Window_Data.IsChecked = false;
        }

        private void Waveform_Show_FFT_Window_Data_Click(object sender, RoutedEventArgs e)
        {
            Show_Oscilloscope_Data = false;
            Waveform_Show_FFT_Window_Data.IsChecked = true;
            Waveform_Show_Oscilloscope_Data.IsChecked = false;
        }

        //---------------------------------------------------------------- spectrum (shared NX_StarWave.DSP library)

        // Computes every record's spectrum; buffers are reused, results double-buffered for the graph.
        private readonly Spectrum_Processor Spectrum = new Spectrum_Processor();

        // Draws the spectrum (decimated for the visible range above 1M bins)
        private Spectrum_View FFT_View;

        // Window, length, units, averaging. Replaced as a whole on the UI thread, read by the processing thread.
        private Spectrum_Settings Spectrum_Options = Spectrum_Settings.Default;

        // Latest result (information tab)
        private Spectrum_Result Last_Spectrum;

        // Bins in the current spectrum (before display interpolation)
        private int FFT_Bins = 250;

        private double[] Phase_Zeros = new double[0];

        private bool Magnitude_dBVrms => Spectrum_Options.Units == Spectrum_Units.dB_rms;

        private void Initialize_FFT_Menus()
        {
            FFT_Menus.Build(Window_Type_Menu, FFT_Length_Menu, FFT_Average_Menu, () => Spectrum_Options, Set_Spectrum_Options, this);
        }

        private void Set_Spectrum_Options(Spectrum_Settings settings)
        {
            Spectrum_Options = settings;
            Window_Type_Label.Content = Window_Functions.Name(settings.Window);
        }

        /// <summary>The menu settings plus the phase and averaging values that live in the window's own properties.</summary>
        private Spectrum_Settings Current_Spectrum_Settings() => Spectrum_Options with
        {
            Average_Count = Math.Max(1, FFT_Average_Value),
            Compute_Phase = Calculate_Phase,
            Phase_In_Degrees = isPhase_Degrees,
            Phase_Threshold_dB = Phase_dB_Magnitude_suppression_Value,
        };

        /// <summary>Spectrum of one record into Frequency / Magnitude / Phase (no per-record allocations).</summary>
        private void Compute_Spectrum(Channel_Waveform_Data CH)
        {
            int n = Math.Min(CH.Data_Points, CH.Y_Data.Length);
            double dt = CH.Total_Time > 0 ? CH.Total_Time / n : (n > 1 ? CH.X_Data[1] - CH.X_Data[0] : 1);
            var r = Spectrum.Process(CH.Y_Data.AsSpan(0, n), dt, CH.Start_Time, Current_Spectrum_Settings());
            Last_Spectrum = r;
            Frequency = r.Frequency;
            Magnitude = r.Magnitude;
            if (r.Phase != null) Phase = r.Phase;
            else
            {
                if (Phase_Zeros.Length != r.Bins) Phase_Zeros = new double[r.Bins];
                Phase = Phase_Zeros;
            }
            SampleRate = r.Sample_Rate;
            FFT_Bins = r.Bins;
            FFT_Size = r.Bins;
            FFT_Max = r.Max;
            FFT_Min = r.Min;
        }

        /// <summary>Window name plus resolution bandwidth and FFT length, for the information tab.</summary>
        private string Spectrum_Description()
        {
            var r = Last_Spectrum;
            if (r == null) return Window_Functions.Name(Spectrum_Options.Window);
            return Window_Functions.Name(r.Window) + ",  RBW " + Axis_Scale_Config.Value_SI_Prefix(r.RBW, 4) + "Hz,  "
                + FFT_Menus.Length_Text(r) + " pt FFT" + (r.Averages > 1 ? ",  " + r.Averages + " avg" : "");
        }
    }
}
