using System;
using System.Numerics;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Forward FFT of real samples, giving the non-negative frequency bins X[0 .. n/2 - 1] (unscaled).
    /// Planned once per length; repeated calls allocate nothing.
    ///
    /// Even lengths pack the samples into a half-length complex FFT (x[2t] + i*x[2t+1]) and split the result, which
    /// is about twice as fast as a full complex FFT and needs half the memory. From 2M samples on, the complex FFT is
    /// the in-place four-step Large_FFT, and the bins are produced on demand (Get_Bins) straight from its output, so
    /// the only large buffer is the N/2-point complex array: 16 bytes per two samples (4 GB for 500M samples).
    /// Odd lengths use a full complex FFT.
    /// </summary>
    public sealed class Real_FFT
    {
        /// <summary>Complex length from which the four-step FFT is used (2M real samples).</summary>
        public const int Large_Threshold = 1 << 20;

        /// <summary>Below this many complex points everything runs on the calling thread.</summary>
        private const int Parallel_Threshold = 1 << 16;
        private const int Chunk = 1 << 15;

        public int Length { get; }

        /// <summary>Number of bins: Length / 2 (DC up to, not including, Nyquist).</summary>
        public int Bins => Length / 2;

        /// <summary>True when the four-step FFT is used.</summary>
        public bool Is_Large => Large != null;

        private readonly bool Even;
        private readonly int Complex_Length;
        private readonly Mixed_Radix_FFT Plan;
        private readonly Large_FFT Large;
        private readonly Complex[] Z;
        private double[] Sequential_Scratch = Array.Empty<double>();
        private readonly System.Collections.Concurrent.ConcurrentBag<double[]> Load_Scratch = new System.Collections.Concurrent.ConcurrentBag<double[]>();

        // Split twiddles W_Length^k = Split_Hi[k >> Split_Shift] * Split_Lo[k & Split_Mask] (2 * sqrt(n) values)
        private readonly Complex[] Split_Lo, Split_Hi;
        private readonly int Split_Shift, Split_Mask;

        public Real_FFT(int length)
        {
            if (length < 2) throw new ArgumentOutOfRangeException(nameof(length), "An FFT needs at least 2 samples.");
            Length = length;
            Even = (length & 1) == 0;
            Complex_Length = Even ? length / 2 : length;
            if (Even && Complex_Length >= Large_Threshold) Large = Large_FFT.Create(Complex_Length);
            if (Large == null) Plan = new Mixed_Radix_FFT(Complex_Length);
            Z = GC.AllocateUninitializedArray<Complex>(Complex_Length);

            if (Even)
            {
                int m = Complex_Length;
                while ((1L << (2 * Split_Shift)) < m) Split_Shift++;
                int lo = 1 << Split_Shift;
                Split_Mask = lo - 1;
                Split_Lo = new Complex[lo];
                for (int j = 0; j < lo; j++) Split_Lo[j] = W(j, length);
                int hi = (int)((m - 1L) >> Split_Shift) + 1;
                Split_Hi = new Complex[hi];
                for (int j = 0; j < hi; j++) Split_Hi[j] = W((long)j << Split_Shift, length);
            }
        }

        private static Complex W(long e, long n)
        {
            double angle = -2.0 * Math.PI * e / n;
            return new Complex(Math.Cos(angle), Math.Sin(angle));
        }

        /// <summary>Transforms samples (zero padded to Length) and writes Bins values into bins.</summary>
        public void Forward(ReadOnlySpan<double> samples, Span<Complex> bins)
        {
            if (bins.Length < Bins) throw new ArgumentException("The bin buffer is shorter than Length / 2.");
            Load(samples, null);
            Transform();
            Get_Bins(0, bins.Slice(0, Bins));
        }

        /// <summary>
        /// Copies the samples (times the window, if any) into the FFT buffer. Positions past samples.Length are zeros,
        /// which is how zero padding is done. The window must have samples.Length points.
        /// </summary>
        public unsafe void Load(ReadOnlySpan<double> samples, Window_Shape window)
        {
            int count = samples.Length;
            if (count > Length) throw new ArgumentException("More samples than the FFT length.");
            if (window != null && window.Is_Rectangular) window = null;
            if (window != null && window.Length != count) throw new ArgumentException("The window length must match the sample count.");

            int n = Complex_Length;
            int chunks = n < Parallel_Threshold ? 1 : (n + Chunk - 1) / Chunk;
            int per = n < Parallel_Threshold ? n : Chunk;
            fixed (double* p = samples)
            {
                IntPtr src = (IntPtr)p;
                if (chunks == 1)
                {
                    if (window != null && Sequential_Scratch.Length < count) Sequential_Scratch = new double[count];
                    Load_Range(src, count, window, 0, n, Sequential_Scratch);
                }
                else Parallel.For(0, chunks, () => Load_Scratch.TryTake(out var a) ? a : new double[2 * Chunk], (c, _, scratch) =>
                {
                    int t0 = c * per;
                    Load_Range(src, count, window, t0, Math.Min(n, t0 + per), scratch);
                    return scratch;
                }, a => Load_Scratch.Add(a));
            }
        }

        // Fills Z[t0 .. t1)
        private unsafe void Load_Range(IntPtr src, int count, Window_Shape window, int t0, int t1, double[] scratch)
        {
            double* x = (double*)src;
            var z = Z;
            int step = Even ? 2 : 1;
            long first = (long)t0 * step;                    // first sample index of the range
            int span = (int)Math.Max(0, Math.Min(count, (long)t1 * step) - first); // real samples in the range
            Span<double> w = default;
            if (window != null && span > 0)
            {
                w = scratch.AsSpan(0, span);
                window.Fill(first, w);
            }
            if (Even)
            {
                for (int t = t0; t < t1; t++)
                {
                    long i = 2L * t;
                    int j = (int)(i - first);
                    double re = i < count ? (window == null ? x[i] : x[i] * w[j]) : 0;
                    double im = i + 1 < count ? (window == null ? x[i + 1] : x[i + 1] * w[j + 1]) : 0;
                    z[t] = new Complex(re, im);
                }
            }
            else
            {
                for (int t = t0; t < t1; t++)
                {
                    int j = (int)(t - first);
                    z[t] = new Complex(t < count ? (window == null ? x[t] : x[t] * w[j]) : 0, 0);
                }
            }
        }

        /// <summary>Runs the FFT on the loaded samples.</summary>
        public void Transform()
        {
            if (Large != null) Large.Forward(Z);
            else Plan.Forward(Z);
        }

        /// <summary>
        /// Writes X[start .. start + dest.Length) in frequency order. Only reads the FFT buffer, so threads can fetch
        /// different ranges at the same time (after Transform).
        /// </summary>
        public void Get_Bins(int start, Span<Complex> dest)
        {
            int count = dest.Length;
            if (start < 0 || start + count > Bins) throw new ArgumentOutOfRangeException(nameof(start));
            var z = Z;
            if (!Even)
            {
                z.AsSpan(start, count).CopyTo(dest);
                return;
            }

            int m = Complex_Length;
            int n1 = Large?.N1 ?? m, n2 = Large?.N2 ?? 1;
            // Position of X[k] is n2 * (k % n1) + k / n1 (identity without Large); walk k up and m - k down.
            int k = start;
            int k1 = k % n1, k2 = k / n1;
            int j = k == 0 ? 0 : m - k;
            int j1 = j % n1, j2 = j / n1;
            for (int i = 0; i < count; i++, k++)
            {
                Complex zk = z[n2 * k1 + k2];
                Complex zm = z[n2 * j1 + j2];
                double zc_re = zm.Real, zc_im = -zm.Imaginary;                       // conj(Z[m - k])
                double e_re = 0.5 * (zk.Real + zc_re), e_im = 0.5 * (zk.Imaginary + zc_im);
                double d_re = zk.Real - zc_re, d_im = zk.Imaginary - zc_im;
                double o_re = 0.5 * d_im, o_im = -0.5 * d_re;                        // (Z - conj) / (2i)
                Complex w = Split_Hi[k >> Split_Shift] * Split_Lo[k & Split_Mask];
                dest[i] = new Complex(e_re + w.Real * o_re - w.Imaginary * o_im, e_im + w.Real * o_im + w.Imaginary * o_re);

                // next k
                if (++k1 == n1) { k1 = 0; k2++; }
                // next partner m - (k + 1): from k = 0 (partner 0) jump to m - 1, otherwise step down
                if (k == 0) { j = m - 1; j1 = j % n1; j2 = j / n1; }
                else if (--j1 < 0) { j1 = n1 - 1; j2--; }
            }
        }
    }
}
