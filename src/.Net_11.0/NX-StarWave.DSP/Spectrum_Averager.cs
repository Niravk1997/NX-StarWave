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

        // Set by Begin for the spectrum being added
        private Spectrum_Average_Mode Mode;
        private bool First;
        private double Weight;

        /// <summary>Spectra added since the last reset.</summary>
        public long Count { get; private set; }

        public void Reset()
        {
            Count = 0;
        }

        /// <summary>Frees the accumulator.</summary>
        public void Release()
        {
            Acc = Array.Empty<double>();
            Bins = 0;
            Count = 0;
        }

        /// <summary>Adds a power spectrum and replaces it with the running average (or max hold).</summary>
        public void Apply(Span<double> power, Spectrum_Average_Mode mode, int average_Count)
        {
            Begin(power.Length, mode, average_Count);
            Apply_Range(0, power);
            End();
        }

        /// <summary>Starts adding a spectrum of `bins` values (then Apply_Range on its parts, then End).</summary>
        public void Begin(int bins, Spectrum_Average_Mode mode, int average_Count)
        {
            Mode = mode;
            if (mode == Spectrum_Average_Mode.Off)
            {
                Count = 0;
                if (Acc.Length > 0) Acc = Array.Empty<double>(); // don't keep gigabytes for nothing
                Bins = 0;
                return;
            }
            if (bins != Bins || Acc.Length < bins)
            {
                Bins = bins;
                if (Acc.Length != bins) { Acc = Array.Empty<double>(); Acc = GC.AllocateUninitializedArray<double>(bins); }
                Count = 0;
            }
            First = Count == 0;
            Weight = 1.0 / Math.Min(Count + 1, Math.Max(1, average_Count));
        }

        /// <summary>Averages power[0..] = bins start.. in place. Different threads may do different ranges.</summary>
        public void Apply_Range(int start, Span<double> power)
        {
            if (Mode == Spectrum_Average_Mode.Off) return;
            var acc = Acc.AsSpan(start, power.Length);
            if (First)
            {
                power.CopyTo(acc);
            }
            else if (Mode == Spectrum_Average_Mode.Peak_Hold)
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
                double weight = Weight;
                for (int i = 0; i < acc.Length; i++)
                {
                    double v = acc[i] + (power[i] - acc[i]) * weight;
                    acc[i] = v;
                    power[i] = v;
                }
            }
        }

        public void End()
        {
            if (Mode != Spectrum_Average_Mode.Off) Count++;
        }
    }
}
