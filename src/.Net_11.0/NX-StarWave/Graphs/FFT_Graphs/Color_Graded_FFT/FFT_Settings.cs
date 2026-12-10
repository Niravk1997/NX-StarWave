using FFT_Shared;
using MahApps.Metro.Controls;
using NX_StarWave.Signal_Processing;
using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Windows;

namespace Color_Graded_FFT
{
    public partial class Color_Graded_FFT_Plotter : MetroWindow
    {
        private void Y_AXIS_dbV_Click(object sender, RoutedEventArgs e)
        {
            Set_Spectrum_Options(Spectrum_Options with { Units = Spectrum_Units.dB_rms });
            Y_AXIS_dbV.IsChecked = true;
            Y_AXIS_V.IsChecked = false;
            Y_AXIS_Units = "dB";
            Axis_Scale_Config.Y_Axis_Units = "dB";
            Graph.Plot.YAxis.Label("Magnitude (dB" + Y_AXIS_Units_Custom + "rms)");
            Reinitialize_FFT_Hitmap = true;
        }

        private void Y_AXIS_V_Click(object sender, RoutedEventArgs e)
        {
            Set_Spectrum_Options(Spectrum_Options with { Units = Spectrum_Units.Linear_rms });
            Y_AXIS_dbV.IsChecked = false;
            Y_AXIS_V.IsChecked = true;
            Y_AXIS_Units = Y_AXIS_Units_Custom;
            Axis_Scale_Config.Y_Axis_Units = Y_AXIS_Units_Custom;
            Graph.Plot.YAxis.Label("Magnitude (Linear " + Y_AXIS_Units_Custom + "rms)");
            Reinitialize_FFT_Hitmap = true;
        }

        private void Reinitialize_FFT_Hitmap_Click(object sender, RoutedEventArgs e)
        {
            Reinitialize_FFT_Hitmap = true;
            Spectrum.Reset_Average();
        }

        //---------------------------------------------------------------- spectrum (shared NX_StarWave.DSP library)

        // Computes every record's spectrum; buffers are reused, results double-buffered for the graph.
        private readonly Spectrum_Processor Spectrum = new Spectrum_Processor();

        // Window, length, units, averaging. Replaced as a whole on the UI thread, read by the processing thread.
        private Spectrum_Settings Spectrum_Options = Spectrum_Settings.Default;

        // Latest result (information tab)
        private Spectrum_Result Last_Spectrum;

        // Bins in the current spectrum (before display interpolation)
        private int FFT_Bins = 250;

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
