using System;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Averages power spectra in place, using one buffer the size of a spectrum whatever the count.
    ///
    /// The old Waveform_Averaging kept every one of the last N spectra (plus their frequency axes) in 2-D arrays
    /// and summed all of them on every acquisition: N x bins x 2 doubles of memory and N x bins work per frame
    /// (1.6 GB and 100M additions per frame for 100 averages of a 1M-point record). Scopes average progressively
    /// instead: the plain mean of the first N spectra, then an exponential average with weight 1/N.
    /// </summary>
    public sealed class Spectrum_Averager
    {
        private double[] Acc = Array.Empty<double>();
        private int Bins;

        /// <summary>Spectra added since the last reset.</summary>
        public long Count { get; private set; }

        public void Reset()
        {
            Count = 0;
        }

        /// <summary>Adds a power spectrum and replaces it with the running average (or max hold).</summary>
        public void Apply(Span<double> power, Spectrum_Average_Mode mode, int average_Count)
        {
            if (mode == Spectrum_Average_Mode.Off)
            {
                Count = 0;
                return;
            }
            if (power.Length != Bins || Acc.Length < power.Length)
            {
                Bins = power.Length;
                if (Acc.Length < Bins) Acc = new double[Bins];
                Count = 0;
            }
            var acc = Acc.AsSpan(0, Bins);
            if (Count == 0)
            {
                power.CopyTo(acc);
                Count = 1;
                return;
            }
            Count++;
            if (mode == Spectrum_Average_Mode.Peak_Hold)
            {
                for (int i = 0; i < acc.Length; i++)
                {
                    double v = Math.Max(acc[i], power[i]);
                    acc[i] = v;
                    power[i] = v;
                }
            }
            else
            {
                double weight = 1.0 / Math.Min(Count, Math.Max(1, average_Count));
                for (int i = 0; i < acc.Length; i++)
                {
                    double v = acc[i] + (power[i] - acc[i]) * weight;
                    acc[i] = v;
                    power[i] = v;
                }
            }
        }
    }
}
