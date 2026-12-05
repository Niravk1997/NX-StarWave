using NX_StarWave.Signal_Processing;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Scope_Display
{
    /// <summary>Scale steps, number formatting and unit helpers used by the scope display (WPF-free).</summary>
    public static class Scope_Math
    {
        public const int Horizontal_Divisions = 10;
        public const int Vertical_Divisions = 8;

        private static readonly double[] Mantissas = { 1, 2, 5 };

        /// <summary>Smallest 1-2-5 value that is >= value (e.g. 0.037 -> 0.05).</summary>
        public static double Step_At_Least(double value)
        {
            if (!(value > 0) || double.IsInfinity(value)) return 1;
            double exp = Math.Floor(Math.Log10(value));
            for (int e = (int)exp - 1; e <= (int)exp + 1; e++)
                foreach (double m in Mantissas)
                {
                    double v = m * Math.Pow(10, e);
                    if (v >= value * (1 - 1e-9)) return Clean(v);
                }
            return Clean(Math.Pow(10, exp + 1));
        }

        /// <summary>Next 1-2-5 step up (direction +1) or down (direction -1) from value.</summary>
        public static double Next_Step(double value, int direction)
        {
            if (!(value > 0)) return 1;
            double exp = Math.Floor(Math.Log10(value) + 1e-9);
            var steps = new List<double>();
            for (int e = (int)exp - 1; e <= (int)exp + 1; e++)
                foreach (double m in Mantissas) steps.Add(Clean(m * Math.Pow(10, e)));
            if (direction > 0)
            {
                foreach (double s in steps) if (s > value * (1 + 1e-9)) return s;
            }
            else
            {
                for (int i = steps.Count - 1; i >= 0; i--) if (steps[i] < value * (1 - 1e-9)) return steps[i];
            }
            return value;
        }

        /// <summary>Removes binary noise such as 0.30000000000000004.</summary>
        private static double Clean(double v) => double.Parse(v.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

        private static readonly string[] Prefix_Up = { "", "k", "M", "G", "T" };
        private static readonly string[] Prefix_Down = { "", "m", "µ", "n", "p", "f" };

        /// <summary>Engineering format with an SI prefix and a fixed number of significant digits: 1.234 mV, 50.0 ns.</summary>
        public static string Format(double value, string unit, int significant = 4)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "---";
            if (value == 0) return "0 " + unit;
            double abs = Math.Abs(value);
            int exp3 = (int)Math.Floor(Math.Log10(abs) / 3);
            exp3 = Math.Max(-5, Math.Min(4, exp3));
            double scaled = value / Math.Pow(1000, exp3);
            // Rounding can carry into the next prefix (999.96 -> 1000.0).
            int int_digits = (int)Math.Floor(Math.Log10(Math.Abs(scaled))) + 1;
            int decimals = Math.Max(0, significant - int_digits);
            double rounded = Math.Round(scaled, decimals);
            if (Math.Abs(rounded) >= 1000 && exp3 < 4)
            {
                exp3++;
                scaled = value / Math.Pow(1000, exp3);
                int_digits = (int)Math.Floor(Math.Log10(Math.Abs(scaled))) + 1;
                decimals = Math.Max(0, significant - int_digits);
                rounded = Math.Round(scaled, decimals);
            }
            // 99.99996 rounds to 100.000: one more integer digit, so one decimal fewer.
            if (decimals > 0 && Math.Abs(rounded) >= Math.Pow(10, int_digits)) { decimals--; rounded = Math.Round(scaled, decimals); }
            string prefix = exp3 >= 0 ? Prefix_Up[exp3] : Prefix_Down[-exp3];
            return rounded.ToString("F" + decimals, CultureInfo.InvariantCulture) + " " + prefix + unit;
        }

        /// <summary>
        /// Unit of a channel from its Channel_Info. NodifyMath sends just the unit ("V"); acquisitions send
        /// "CH1,\"s\",\"Volts\"". Common long names are shortened.
        /// </summary>
        public static string Units_From_Info(string info, string fallback = "V")
        {
            if (string.IsNullOrWhiteSpace(info)) return fallback;
            string u = info;
            var parts = info.Split(',');
            if (parts.Length >= 3) u = parts[2];
            u = u.Trim().Trim('"').Trim();
            switch (u.ToLowerInvariant())
            {
                case "": return fallback;
                case "volts": case "volt": return "V";
                case "amps": case "amperes": case "amp": return "A";
                case "watts": return "W";
                default: return u.Length > 6 ? fallback : u;
            }
        }

        /// <summary>First index i with x[i] >= t (x sorted ascending), in [0, n].</summary>
        public static int Lower_Bound(double[] x, int n, double t)
        {
            int lo = 0, hi = n;
            while (lo < hi)
            {
                int m = (lo + hi) >> 1;
                if (x[m] < t) lo = m + 1; else hi = m;
            }
            return lo;
        }

        /// <summary>Linearly interpolated value at time t, NaN outside the record.</summary>
        public static double Value_At(double[] x, double[] y, int n, double t)
        {
            if (n == 0 || t < x[0] || t > x[n - 1]) return double.NaN;
            int i = Lower_Bound(x, n, t);
            if (i <= 0) return y[0];
            if (i >= n) return y[n - 1];
            double x0 = x[i - 1], x1 = x[i];
            if (x1 == x0) return y[i];
            return y[i - 1] + (y[i] - y[i - 1]) * (t - x0) / (x1 - x0);
        }
    }

    /// <summary>
    /// Turns a waveform into what one grid draws for a time window and pixel width:
    ///   - zoomed in (fewer samples than pixels): the samples themselves, optionally sin(x)/x-interpolated by the caller,
    ///   - zoomed out: the min and max of every pixel column, so narrow glitches on a 100M-point record still show.
    /// Points are in (time, value) so the caller maps them to pixels.
    /// </summary>
    public static class Trace_Decimator
    {
        public readonly struct Result
        {
            /// <summary>True: Times/Values are columns of min/max pairs (2 points per column). False: plain samples.</summary>
            public readonly bool Is_Envelope;
            public readonly double[] Times;
            public readonly double[] Values;
            public readonly int Count;
            public Result(bool envelope, double[] t, double[] v, int count) { Is_Envelope = envelope; Times = t; Values = v; Count = count; }
        }

        public static Result Decimate(double[] x, double[] y, int n, double t0, double t1, int columns)
        {
            n = Math.Min(n, Math.Min(x?.Length ?? 0, y?.Length ?? 0));
            if (n == 0 || !(t1 > t0) || columns < 1) return new Result(false, Array.Empty<double>(), Array.Empty<double>(), 0);

            // One sample of margin on each side so lines run off the edges instead of stopping short.
            int i0 = Math.Max(0, Scope_Math.Lower_Bound(x, n, t0) - 1);
            int i1 = Math.Min(n, Scope_Math.Lower_Bound(x, n, t1) + 1);
            int count = i1 - i0;
            if (count <= 0) return new Result(false, Array.Empty<double>(), Array.Empty<double>(), 0);

            if (count <= columns * 2)
            {
                var t = new double[count];
                var v = new double[count];
                Array.Copy(x, i0, t, 0, count);
                Array.Copy(y, i0, v, 0, count);
                return new Result(false, t, v, count);
            }

            var times = new double[columns * 2];
            var values = new double[columns * 2];
            double col_width = (t1 - t0) / columns;
            int k = 0;
            int i = i0;
            for (int c = 0; c < columns && i < i1; c++)
            {
                double end = t0 + (c + 1) * col_width;
                if (c == columns - 1) end = double.PositiveInfinity;
                double mn = double.PositiveInfinity, mx = double.NegativeInfinity;
                int first = i;
                while (i < i1 && x[i] < end)
                {
                    double v = y[i];
                    if (v < mn) mn = v;
                    if (v > mx) mx = v;
                    i++;
                }
                if (i == first) continue; // empty column
                double tc = t0 + (c + 0.5) * col_width;
                // Order the pair so the line continues from the previous column's last point.
                bool down = k > 0 && Math.Abs(values[k - 1] - mx) < Math.Abs(values[k - 1] - mn);
                times[k] = tc; values[k] = down ? mx : mn; k++;
                times[k] = tc; values[k] = down ? mn : mx; k++;
            }
            return new Result(true, times, values, k);
        }

        /// <summary>
        /// sin(x)/x reconstruction of the samples between t0 and t1, the way a scope draws a sparse record: a 500-point
        /// 100 MHz sine at 2 GS/s has only 20 samples per cycle, which straight lines turn into a polygon. Upsamples
        /// the visible slice (plus filter margin) so there are about two points per pixel column. Returns null when the
        /// slice is already dense, the spacing is not uniform, or there is too little data.
        /// </summary>
        public static Result? Sinc(double[] x, double[] y, int n, double t0, double t1, int columns)
        {
            n = Math.Min(n, Math.Min(x?.Length ?? 0, y?.Length ?? 0));
            if (n < 4 || !(t1 > t0) || columns < 1) return null;
            int i0 = Math.Max(0, Scope_Math.Lower_Bound(x, n, t0) - 1);
            int i1 = Math.Min(n, Scope_Math.Lower_Bound(x, n, t1) + 1);
            int count = i1 - i0;
            if (count < 2 || count * 3 > columns) return null;

            double dx = (x[n - 1] - x[0]) / (n - 1);
            if (!(dx > 0)) return null;
            // Uniform sampling only: check the visible slice against the average spacing.
            for (int i = i0 + 1; i < i1; i++)
                if (Math.Abs(x[i] - x[i - 1] - dx) > dx * 1e-3) return null;

            int factor = (int)Math.Min(64, Math.Ceiling(2.0 * columns / count));
            if (factor < 2) return null;
            int margin = Sinc_Resampler.Half_Width;
            int j0 = Math.Max(0, i0 - margin), j1 = Math.Min(n, i1 + margin);
            int len = j1 - j0;
            var up = new double[len * factor];
            Sinc_Resampler.Resample(new ReadOnlySpan<double>(y, j0, len), factor, up);

            // Keep only the points from sample i0 to sample i1 - 1.
            int k0 = (i0 - j0) * factor, k1 = (i1 - 1 - j0) * factor;
            int m = k1 - k0 + 1;
            var times = new double[m];
            var values = new double[m];
            double step = dx / factor;
            for (int k = 0; k < m; k++)
            {
                times[k] = x[i0] + k * step;
                values[k] = up[k0 + k];
            }
            return new Result(false, times, values, m);
        }
    }
}
