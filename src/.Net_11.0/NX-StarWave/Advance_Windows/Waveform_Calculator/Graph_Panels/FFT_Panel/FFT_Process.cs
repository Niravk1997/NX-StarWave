using NX_StarWave.Signal_Processing;
using System;
using System.Windows.Controls;

namespace FFT_Panel
{
    public partial class FFT_Panel : UserControl
    {
        // Shared NX_StarWave.DSP spectrum: plan, window and buffers are reused between evaluations
        private readonly Spectrum_Processor Spectrum = new Spectrum_Processor();

        private void Calculate_FFT()
        {
            int n = Math.Min(Data_Points, Y_Data.Length);
            double dt = Total_Time > 0 ? Total_Time / n : (n > 1 ? X_Data[1] - X_Data[0] : 1);
            var settings = Spectrum_Settings.Default with
            {
                Window = Window_Functions.From_Index(FFT_Window),
                Units = FFT_Units_dB ? Spectrum_Units.dB_rms : Spectrum_Units.Linear_rms,
                Compute_Phase = Show_Phase,
                Phase_In_Degrees = Phase_Units_Degree,
                Phase_Threshold_dB = Phase_Ignore_Value,
            };
            Spectrum_Result r = Spectrum.Process(Y_Data.AsSpan(0, n), dt, Start_Time, settings);

            double[] Frequency = r.Frequency;
            double[] Magnitude = r.Magnitude;
            double[] Phase = r.Phase;

            //Apply Interpolation if enabled
            if (Apply_Interpolation && r.Bins <= Graph_Shared.Spectrum_View.Interpolation_Limit)
            {
                if (Show_Phase)
                {
                    double[] Throwaway_Array;
                    (Throwaway_Array, Phase) = FFT_Interpolation.Interpolation_Results(Frequency, Phase, Interpolation_Factor, Frequency[0], Frequency[r.Bins - 1], r.Bins);
                }
                (Frequency, Magnitude) = FFT_Interpolation.Interpolation_Results(Frequency, Magnitude, Interpolation_Factor, Frequency[0], Frequency[r.Bins - 1], r.Bins);
            }

            this.Magnitude = Magnitude;
            this.Frequency = Frequency;
            if (Show_Phase)
            {
                this.Phase = Phase;
            }
        }
    }
}
