using System;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Shared single-sided spectrum scaling used by every FFT window.
    /// Previously each window had its own copy of this math (17 places).
    /// </summary>
    public static class Spectrum_Scaling
    {
        /// <summary>Lowest magnitude reported, so Log10 never returns -Infinity (-400 dB floor).</summary>
        public const double Minimum_Rms = 1e-20;

        private static readonly double Sqrt2 = Math.Sqrt(2.0);

        /// <summary>
        /// Converts the raw (unscaled) magnitude of FFT bin <paramref name="bin"/> to an RMS amplitude.
        /// AC bins: |X| * 2/N / sqrt(2). DC bin (0): |X| / N, because DC is not mirrored
        /// into negative frequencies and its RMS equals its value.
        /// </summary>
        public static double Bin_Rms(int bin, int fft_Length, double window_Gain_Correction, double raw_Magnitude)
        {
            double amplitude = raw_Magnitude * window_Gain_Correction / fft_Length;
            return bin == 0 ? amplitude : amplitude * Sqrt2; // (2/N)/sqrt(2) == sqrt(2)/N
        }

        /// <summary>RMS amplitude to dB (e.g. dBV rms), clamped so silence gives a finite value.</summary>
        public static double To_dB(double rms)
        {
            return 20.0 * Math.Log10(Math.Max(rms, Minimum_Rms));
        }

        /// <summary>Converts magnitudes (dB or linear RMS) to linear power in place, for averaging.</summary>
        public static void To_Power(double[] magnitude, int count, bool is_dB)
        {
            for (int i = 0; i < count; i++)
            {
                magnitude[i] = is_dB ? Math.Pow(10.0, magnitude[i] / 10.0) : magnitude[i] * magnitude[i];
            }
        }

        /// <summary>Converts averaged linear power back to dB or linear RMS in place.</summary>
        public static void From_Power(double[] power, int count, bool is_dB)
        {
            for (int i = 0; i < count; i++)
            {
                double p = Math.Max(power[i], Minimum_Rms * Minimum_Rms);
                power[i] = is_dB ? 10.0 * Math.Log10(p) : Math.Sqrt(p);
            }
        }
    }
}
