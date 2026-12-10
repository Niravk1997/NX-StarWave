using System;
using System.Numerics;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Forward FFT of real samples, returning the non-negative frequency bins X[0 .. n/2 - 1] (unscaled).
    /// Planned once per length; repeated calls allocate nothing.
    ///
    /// Even lengths pack the samples into a half-length complex FFT (x[2t] + i*x[2t+1]) and split the result,
    /// which is about twice as fast as a full complex FFT and needs half the memory. Odd lengths use a full
    /// complex FFT. Any length works (Mixed_Radix_FFT handles non powers of two).
    /// </summary>
    public sealed class Real_FFT
    {
        public int Length { get; }

        /// <summary>Number of bins written by Forward: Length / 2 (DC up to, not including, Nyquist).</summary>
        public int Bins => Length / 2;

        private readonly Mixed_Radix_FFT Plan;
        private readonly Complex[] Buffer;
        private readonly Complex[] Split_Twiddles; // exp(-2*pi*i*k/n), k < n/2 (even lengths only)

        public Real_FFT(int length)
        {
            if (length < 2) throw new ArgumentOutOfRangeException(nameof(length), "An FFT needs at least 2 samples.");
            Length = length;
            bool even = (length & 1) == 0;
            int fft_Length = even ? length / 2 : length;
            Plan = new Mixed_Radix_FFT(fft_Length);
            Buffer = new Complex[fft_Length];
            if (even)
            {
                Split_Twiddles = new Complex[length / 2];
                for (int k = 0; k < length / 2; k++)
                {
                    double angle = -2.0 * Math.PI * k / length;
                    Split_Twiddles[k] = new Complex(Math.Cos(angle), Math.Sin(angle));
                }
            }
        }

        /// <summary>
        /// Transforms samples (Length values; positions past samples.Length are treated as zeros, which is how
        /// zero padding is done) and writes Bins complex values into bins.
        /// </summary>
        public void Forward(ReadOnlySpan<double> samples, Span<Complex> bins)
        {
            if (samples.Length > Length) throw new ArgumentException("More samples than the FFT length.");
            if (bins.Length < Bins) throw new ArgumentException("The bin buffer is shorter than Length / 2.");
            int n = Length, half = n / 2, count = samples.Length;
            var z = Buffer;

            if (Split_Twiddles != null)
            {
                for (int t = 0; t < half; t++)
                {
                    int i = 2 * t;
                    double re = i < count ? samples[i] : 0;
                    double im = i + 1 < count ? samples[i + 1] : 0;
                    z[t] = new Complex(re, im);
                }
                Plan.Forward(z);
                // Even part E[k] = (Z[k] + conj(Z[h-k])) / 2, odd part O[k] = (Z[k] - conj(Z[h-k])) / (2i),
                // X[k] = E[k] + W^k * O[k]
                for (int k = 0; k < half; k++)
                {
                    Complex zk = z[k];
                    Complex zc = Complex.Conjugate(z[k == 0 ? 0 : half - k]);
                    Complex even = (zk + zc) * 0.5;
                    Complex odd = (zk - zc) * new Complex(0, -0.5);
                    bins[k] = even + Split_Twiddles[k] * odd;
                }
            }
            else
            {
                for (int t = 0; t < n; t++) z[t] = new Complex(t < count ? samples[t] : 0, 0);
                Plan.Forward(z);
                z.AsSpan(0, half).CopyTo(bins);
            }
        }
    }
}
