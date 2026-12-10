using System;
using System.Collections.Concurrent;
using System.Numerics;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// In-place forward FFT for very long transforms (tens to hundreds of millions of points), using the
    /// four-step algorithm: N = N1 * N2 is done as N2 FFTs of length N1 (columns), a twiddle multiply, and N1 FFTs of
    /// length N2 (rows). Each small FFT fits in the CPU cache and runs on its own thread, and no second N-point
    /// buffer is needed (the Stockham FFT needs one), so a 250M-point transform takes 4 GB instead of 8 GB.
    ///
    /// The final transpose is skipped: X[k1 + N1*k2] is left at data[N2*k1 + k2]. Position(k) gives the place of X[k].
    /// </summary>
    public sealed class Large_FFT
    {
        /// <summary>Columns gathered at a time: whole cache lines are used when reading the strided columns.</summary>
        private const int Column_Block = 8;

        public int Length { get; }
        /// <summary>Column FFT length (number of rows).</summary>
        public int N1 { get; }
        /// <summary>Row FFT length.</summary>
        public int N2 { get; }

        private readonly Mixed_Radix_FFT Column_Plan, Row_Plan;

        // W_N^e = Twiddle_Hi[e >> Shift] * Twiddle_Lo[e & Mask]: exact to one complex multiply, 2*sqrt(N) values
        private readonly Complex[] Twiddle_Lo, Twiddle_Hi;
        private readonly int Shift, Mask;

        // Per-thread scratch, reused across calls
        private readonly ConcurrentBag<Complex[]> Scratch = new ConcurrentBag<Complex[]>();
        private int Scratch_Length => Math.Max(Column_Block * N1 + N1, 2 * N2);

        private Large_FFT(int length, int n1, int n2)
        {
            Length = length;
            N1 = n1;
            N2 = n2;
            Column_Plan = new Mixed_Radix_FFT(n1);
            Row_Plan = new Mixed_Radix_FFT(n2);

            Shift = 0;
            while ((1L << (2 * Shift)) < length) Shift++;   // 2^Shift >= sqrt(N)
            int lo = 1 << Shift;
            Mask = lo - 1;
            Twiddle_Lo = new Complex[lo];
            for (int j = 0; j < lo; j++) Twiddle_Lo[j] = W(j, length);
            int hi = (int)((length - 1L) >> Shift) + 1;
            Twiddle_Hi = new Complex[hi];
            for (int j = 0; j < hi; j++) Twiddle_Hi[j] = W(((long)j << Shift) % length, length);
        }

        private static Complex W(long e, long n)
        {
            double angle = -2.0 * Math.PI * e / n;
            return new Complex(Math.Cos(angle), Math.Sin(angle));
        }

        /// <summary>Plans a length (null if it has a prime factor above 64 or is too short to split).</summary>
        public static Large_FFT Create(int length)
        {
            if (length < 16) return null;
            // Divisor nearest sqrt(N) from below; any divisor of a smooth number is smooth.
            int n1 = (int)Math.Sqrt(length);
            while (n1 > 1 && length % n1 != 0) n1--;
            if (n1 < 2) return null;
            int n2 = length / n1;
            if (!Smooth(n1) || !Smooth(n2)) return null;
            return new Large_FFT(length, n1, n2);
        }

        /// <summary>True when every prime factor is at most 64 (what Mixed_Radix_FFT does without Bluestein).</summary>
        public static bool Smooth(int n)
        {
            for (int p = 2; p <= 64 && n > 1; p++) while (n % p == 0) n /= p;
            return n == 1;
        }

        /// <summary>Index in the data array where X[k] ends up.</summary>
        public int Position(int k) => N2 * (k % N1) + k / N1;

        /// <summary>Transforms data in place (output in the order given by Position).</summary>
        public void Forward(Complex[] data)
        {
            if (data.Length < Length) throw new ArgumentException("Data shorter than the FFT length.");
            int n1 = N1, n2 = N2;

            // Step 1: column FFTs (length N1, stride N2), then the twiddle W_N^(n2*k1)
            int blocks = (n2 + Column_Block - 1) / Column_Block;
            Parallel.For(0, blocks, () => Rent(), (block, _, scratch) =>
            {
                int c0 = block * Column_Block, width = Math.Min(Column_Block, n2 - c0);
                var cols = scratch.AsSpan(0, Column_Block * n1);
                var work = scratch.AsSpan(Column_Block * n1, n1);
                for (int r = 0, src = c0; r < n1; r++, src += n2)
                    for (int b = 0; b < width; b++) cols[b * n1 + r] = data[src + b];
                for (int b = 0; b < width; b++)
                {
                    var col = cols.Slice(b * n1, n1);
                    Column_Plan.Forward(col, work);
                    int column = c0 + b;
                    // e = column * k1 grows by `column` per row
                    for (int k1 = 0, e = 0; k1 < n1; k1++, e += column)
                        col[k1] *= Twiddle_Hi[e >> Shift] * Twiddle_Lo[e & Mask];
                }
                for (int r = 0, dst = c0; r < n1; r++, dst += n2)
                    for (int b = 0; b < width; b++) data[dst + b] = cols[b * n1 + r];
                return scratch;
            }, Return);

            // Step 2: row FFTs (length N2, contiguous)
            Parallel.For(0, n1, () => Rent(), (row, _, scratch) =>
            {
                Row_Plan.Forward(data.AsSpan(row * n2, n2), scratch.AsSpan(0, n2));
                return scratch;
            }, Return);
        }

        private Complex[] Rent() => Scratch.TryTake(out var a) ? a : new Complex[Scratch_Length];
        private void Return(Complex[] a) => Scratch.Add(a);
    }
}
