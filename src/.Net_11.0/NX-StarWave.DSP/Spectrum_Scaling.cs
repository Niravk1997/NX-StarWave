using System;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>dB conversion with a finite floor (the scaling itself lives in Spectrum_Processor).</summary>
    public static class Spectrum_Scaling
    {
        /// <summary>Lowest magnitude reported, so Log10 never returns -Infinity (-400 dB floor).</summary>
        public const double Minimum_Rms = 1e-20;

        /// <summary>RMS amplitude to dB (e.g. dBV rms), clamped so silence gives a finite value.</summary>
        public static double To_dB(double rms)
        {
            return 20.0 * Math.Log10(Math.Max(rms, Minimum_Rms));
        }
    }
}
