using System;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Band-limited sin(x)/x interpolation as oscilloscopes do it: a Kaiser-windowed sinc FIR filter applied
    /// polyphase. Output point k lies at x0 + k * dx / factor, so every original sample is reproduced exactly
    /// (phase 0) and the points in between are reconstructed from the neighbouring samples.
    ///
    /// The kernel is finite (Half_Width samples on each side), so the cost is O(N * factor * 2 * Half_Width)
    /// instead of the O(N^2 * factor) of an untruncated sinc sum, and there is no ringing from cutting the
    /// sum off at the ends of the record: the record is extended by mirroring it at both ends.
    /// </summary>
    public static class Sinc_Resampler
    {
        /// <summary>Samples used on each side of an interpolated point (32-tap filter).</summary>
        public const int Half_Width = 16;

        /// <summary>Kaiser window shape: about 80 dB stop-band rejection with the 32-tap kernel.</summary>
        private const double Kaiser_Beta = 8.0;

        private static readonly object Cache_Lock = new object();
        private static int Cached_Factor = -1;
        private static double[][] Cached_Phases;

        /// <summary>
        /// Upsamples y by an integer factor into output (length >= y.Length * factor).
        /// output[k * factor] == y[k]; the last factor-1 points (past the final sample) hold its value.
        /// </summary>
        public static void Resample(ReadOnlySpan<double> y, int factor, Span<double> output)
        {
            int n = y.Length;
            if (factor < 1) throw new ArgumentOutOfRangeException(nameof(factor));
            if (output.Length < n * factor) throw new ArgumentException("Output must hold y.Length * factor points.");
            if (n == 0) return;
            if (n == 1 || factor == 1)
            {
                for (int k = 0; k < n * factor; k++) output[k] = y[k / factor];
                return;
            }

            double[][] phases = Get_Phases(factor);
            var input = y.ToArray();
            var result = new double[n * factor];

            void Range(int i0, int i1)
            {
                for (int i = i0; i < i1; i++)
                {
                    result[i * factor] = input[i]; //original sample, exactly
                    if (i == n - 1)
                    {
                        //Past the last sample there is no data: hold the final value instead of inventing a curve
                        for (int p = 1; p < factor; p++) result[i * factor + p] = input[i];
                        continue;
                    }
                    for (int p = 1; p < factor; p++)
                    {
                        double[] h = phases[p];
                        double sum = 0;
                        //taps j = -Half_Width + 1 .. Half_Width around the point between sample i and i + 1
                        int first = i - Half_Width + 1;
                        if (first >= 0 && i + Half_Width < n)
                        {
                            for (int t = 0; t < h.Length; t++) sum += h[t] * input[first + t];
                        }
                        else
                        {
                            for (int t = 0; t < h.Length; t++) sum += h[t] * input[Mirror(first + t, n)];
                        }
                        result[i * factor + p] = sum;
                    }
                }
            }

            if ((long)n * factor >= 1 << 16)
            {
                int chunks = Math.Min(n, Environment.ProcessorCount * 4);
                Parallel.For(0, chunks, c => Range((int)((long)n * c / chunks), (int)((long)n * (c + 1) / chunks)));
            }
            else
            {
                Range(0, n);
            }

            result.AsSpan().CopyTo(output);
        }

        /// <summary>Whole-sample symmetric reflection: -1 -> 1, n -> n - 2.</summary>
        private static int Mirror(int index, int n)
        {
            int period = 2 * (n - 1);
            index %= period;
            if (index < 0) index += period;
            return index < n ? index : period - index;
        }

        //Filter coefficients for each fractional position p / factor, normalized to unity DC gain
        private static double[][] Get_Phases(int factor)
        {
            lock (Cache_Lock)
            {
                if (factor == Cached_Factor) return Cached_Phases;

                var phases = new double[factor][];
                double i0_Beta = Bessel_I0(Kaiser_Beta);
                for (int p = 1; p < factor; p++)
                {
                    double fraction = (double)p / factor;
                    var h = new double[2 * Half_Width];
                    double total = 0;
                    for (int t = 0; t < h.Length; t++)
                    {
                        int j = t - Half_Width + 1;          //tap position relative to sample i
                        double x = fraction - j;              //distance from the tap, in samples
                        double r = x / Half_Width;            //-1..1 across the kernel
                        double window = Math.Abs(r) < 1 ? Bessel_I0(Kaiser_Beta * Math.Sqrt(1 - r * r)) / i0_Beta : 0;
                        h[t] = Sinc(x) * window;
                        total += h[t];
                    }
                    for (int t = 0; t < h.Length; t++) h[t] /= total;
                    phases[p] = h;
                }
                Cached_Phases = phases;
                Cached_Factor = factor;
                return phases;
            }
        }

        private static double Sinc(double x)
        {
            if (x == 0) return 1;
            double px = Math.PI * x;
            return Math.Sin(px) / px;
        }

        //Modified Bessel function of the first kind, order 0 (series expansion)
        private static double Bessel_I0(double x)
        {
            double sum = 1, term = 1, half = x / 2;
            for (int k = 1; k < 50; k++)
            {
                term *= half / k;
                double t2 = term * term;
                sum += t2;
                if (t2 < sum * 1e-17) break;
            }
            return sum;
        }
    }
}
