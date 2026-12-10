using System;
using System.Collections.Generic;

namespace Auto_Measurements
{
    /// <summary>
    /// Measures one waveform record the way an oscilloscope does. Results are computed lazily and cached, so asking for
    /// several measurements only pays for the passes they need:
    ///   - one pass for min/max/mean/RMS,
    ///   - one histogram pass for Top/Base,
    ///   - one pass for mid-level edges.
    ///
    /// Timing is based on mid-level crossings with hysteresis, and every crossing time is linearly interpolated between
    /// the two samples around it, so results are not limited to the sample interval. The first partial transition at the
    /// start of the record is never counted as an edge. WPF-free so it can be tested anywhere.
    /// </summary>
    public sealed class Waveform_Analyzer
    {
        private readonly double[] X;
        private readonly double[] Y;
        private readonly int N;
        private readonly int O; // first sample (a gate inside a record is analyzed in place, without copying)
        private readonly Measurement_Settings S;

        public Waveform_Analyzer(double[] X_Values, double[] Y_Values, int Data_Points, Measurement_Settings Settings = null)
            : this(X_Values, Y_Values, 0, Data_Points, Settings)
        {
        }

        /// <summary>Analyzes samples [start, start + count) of the arrays.</summary>
        public Waveform_Analyzer(double[] X_Values, double[] Y_Values, int start, int count, Measurement_Settings Settings = null)
        {
            Y = Y_Values ?? Array.Empty<double>();
            X = X_Values ?? Array.Empty<double>();
            O = Math.Clamp(start, 0, Math.Min(Y.Length, X.Length));
            N = Math.Max(0, Math.Min(count, Math.Min(Y.Length, X.Length) - O));
            S = Settings ?? Measurement_Settings.Create_Default();
        }

        public int Points => N;

        // ---------------------------------------------------------------- basic statistics

        private bool basic_done;
        private double min = double.NaN, max = double.NaN, mean = double.NaN, rms = double.NaN, sdev = double.NaN;

        private void Basic()
        {
            if (basic_done) return;
            basic_done = true;
            if (N == 0) return;
            double mn = double.PositiveInfinity, mx = double.NegativeInfinity, sum = 0, sum2 = 0;
            for (int i = 0; i < N; i++)
            {
                double v = Y[O + i];
                if (v < mn) mn = v;
                if (v > mx) mx = v;
                sum += v;
                sum2 += v * v;
            }
            min = mn; max = mx;
            mean = sum / N;
            rms = Math.Sqrt(sum2 / N);
            // Second pass for the deviation avoids the cancellation of sum2/N - mean^2 on signals with a big DC offset.
            double acc = 0;
            for (int i = 0; i < N; i++) { double d = Y[O + i] - mean; acc += d * d; }
            sdev = N > 1 ? Math.Sqrt(acc / (N - 1)) : 0;
        }

        public double Minimum { get { Basic(); return min; } }
        public double Maximum { get { Basic(); return max; } }
        public double Mean { get { Basic(); return mean; } }
        public double RMS { get { Basic(); return rms; } }
        /// <summary>Sample standard deviation (n - 1), the same definition as MathNet's ArrayStatistics.StandardDeviation.</summary>
        public double Std_Dev { get { Basic(); return sdev; } }

        // ---------------------------------------------------------------- top / base

        private bool levels_done;
        private double top = double.NaN, bas = double.NaN;

        private void Levels()
        {
            if (levels_done) return;
            levels_done = true;
            Basic();
            if (N == 0) return;
            if (S.Top_Base == Top_Base_Method.Min_Max || max - min <= 0 || N < 16)
            {
                top = max; bas = min;
                return;
            }

            // Coarse bins on purpose: with a few hundred noisy 8-bit samples, a fine histogram's tallest bin is mostly
            // chance. 64 bins = 1.6% of the range each.
            const int Bins = 64;
            var count = new int[Bins];
            var sum = new double[Bins];
            double scale = Bins / (max - min);
            for (int i = 0; i < N; i++)
            {
                int b = (int)((Y[O + i] - min) * scale);
                if (b >= Bins) b = Bins - 1;
                count[b]++;
                sum[b] += Y[O + i];
            }

            top = Mode_Level(count, sum, Bins / 2, Bins, max);
            bas = Mode_Level(count, sum, 0, Bins / 2, min);
        }

        /// <summary>
        /// The flat level in bins [from, to): the most populated bin, if it holds at least a quarter of that half's samples,
        /// refined to the mean of the samples in it. Pulses and square waves sit on their top and base levels most of the
        /// time and pass easily. A sine spends about 16% of its upper half in the top bin and a triangle about 3%, so they
        /// have no flat level and fall back to Max / Min, as on a scope.
        /// </summary>
        private static double Mode_Level(int[] count, double[] sum, int from, int to, double fallback)
        {
            int best = -1;
            long total = 0;
            for (int b = from; b < to; b++)
            {
                total += count[b];
                if (count[b] > 0 && (best < 0 || count[b] > count[best])) best = b;
            }
            if (best < 0 || count[best] < 3 || count[best] < 0.25 * total) return fallback;
            return sum[best] / count[best];
        }

        public double Top { get { Levels(); return top; } }
        public double Base { get { Levels(); return bas; } }
        public double Amplitude { get { Levels(); return top - bas; } }

        private double Level(double percent) => Base + Amplitude * percent / 100.0;
        public double Low_Level => Level(S.Low_Percent);
        public double Mid_Level => Level(S.Mid_Percent);
        public double High_Level => Level(S.High_Percent);

        // ---------------------------------------------------------------- edges

        /// <summary>A mid-level crossing. Index is the first sample past the crossing.</summary>
        public readonly struct Edge
        {
            public readonly double Time;
            public readonly int Index;
            public readonly bool Rising;
            public Edge(double time, int index, bool rising) { Time = time; Index = index; Rising = rising; }
        }

        private Edge[] edges;

        /// <summary>All mid-level edges in time order. With hysteresis they strictly alternate rising/falling.</summary>
        public IReadOnlyList<Edge> Edges
        {
            get
            {
                if (edges == null) edges = Find_Edges();
                return edges;
            }
        }

        private Edge[] Find_Edges()
        {
            Levels();
            var list = new List<Edge>();
            double amp = top - bas;
            if (N < 2 || !(amp > 0)) return list.ToArray();

            double mid = Mid_Level;
            double h = Math.Max(0, S.Hysteresis_Percent) / 200.0 * amp; // half band
            double upper = mid + h, lower = mid - h;

            // State 0 = unknown, -1 = below band, +1 = above band. Starting unknown means a record that begins inside or
            // above the band does not produce a fake edge at its first sample.
            int state = 0;
            for (int i = 0; i < N; i++)
            {
                double v = Y[O + i];
                if (state <= 0 && v > upper)
                {
                    if (state < 0) list.Add(new Edge(Crossing_Back(i, mid, true), i, true));
                    state = 1;
                }
                else if (state >= 0 && v < lower)
                {
                    if (state > 0) list.Add(new Edge(Crossing_Back(i, mid, false), i, false));
                    state = -1;
                }
            }
            return list.ToArray();
        }

        /// <summary>Walks back from sample i (already past the level) to the last crossing of level and interpolates its time.</summary>
        private double Crossing_Back(int i, double level, bool rising)
        {
            int j = i;
            if (rising) { while (j > 0 && Y[O + j - 1] > level) j--; }
            else { while (j > 0 && Y[O + j - 1] < level) j--; }
            if (j == 0) return X[O + 0];
            return Interpolate_Time(j - 1, j, level);
        }

        private double Interpolate_Time(int a, int b, double level)
        {
            double ya = Y[O + a], yb = Y[O + b];
            if (yb == ya) return X[O + b];
            double f = (level - ya) / (yb - ya);
            if (f < 0) f = 0; else if (f > 1) f = 1;
            return X[O + a] + f * (X[O + b] - X[O + a]);
        }

        private double[] Edge_Times(bool rising)
        {
            var e = Edges;
            var t = new List<double>(e.Count / 2 + 1);
            for (int i = 0; i < e.Count; i++) if (e[i].Rising == rising) t.Add(e[i].Time);
            return t.ToArray();
        }

        /// <summary>Edges of the slope used for period/cycle measurements: rising, unless there are fewer than two.</summary>
        private double[] Cycle_Edges()
        {
            var r = Edge_Times(true);
            if (r.Length >= 2) return r;
            var f = Edge_Times(false);
            return f.Length >= 2 ? f : r;
        }

        // ---------------------------------------------------------------- timing measurements

        public double[] Periods()
        {
            var t = Cycle_Edges();
            if (t.Length < 2) return Array.Empty<double>();
            var p = new double[t.Length - 1];
            for (int i = 1; i < t.Length; i++) p[i - 1] = t[i] - t[i - 1];
            return p;
        }

        /// <summary>
        /// Period of the record: the slope of a least-squares line through all edge times against cycle number, with
        /// rising and falling edges sharing the slope (each slope keeps its own offset). On a clean signal this equals
        /// span / cycles. With noisy edges it uses every edge instead of only the first and last, which halves the scatter
        /// between records on the uploaded 100 MHz recording. Per-cycle values (Periods) are still the plain differences.
        /// </summary>
        public double Period
        {
            get
            {
                double sxy = 0, sxx = 0;
                foreach (bool rising in new[] { true, false })
                {
                    var t = Edge_Times(rising);
                    int n = t.Length;
                    if (n < 2) continue;
                    double k_mean = (n - 1) / 2.0, t_mean = 0;
                    for (int k = 0; k < n; k++) t_mean += t[k];
                    t_mean /= n;
                    for (int k = 0; k < n; k++)
                    {
                        double dk = k - k_mean;
                        sxy += dk * (t[k] - t_mean);
                        sxx += dk * dk;
                    }
                }
                return sxx > 0 ? sxy / sxx : double.NaN;
            }
        }

        public double Frequency
        {
            get
            {
                double p = Period;
                return p > 0 ? 1.0 / p : double.NaN;
            }
        }

        private double[] Widths(bool positive)
        {
            var e = Edges;
            var w = new List<double>();
            for (int i = 0; i + 1 < e.Count; i++)
                if (e[i].Rising == positive && e[i + 1].Rising != positive) w.Add(e[i + 1].Time - e[i].Time);
            return w.ToArray();
        }

        private double[] Duties(bool positive)
        {
            var e = Edges;
            var d = new List<double>();
            for (int i = 0; i + 2 < e.Count; i++)
            {
                if (e[i].Rising != positive) continue;
                double period = e[i + 2].Time - e[i].Time;
                if (period > 0) d.Add(100.0 * (e[i + 1].Time - e[i].Time) / period);
            }
            return d.ToArray();
        }

        /// <summary>
        /// Transition times between two reference levels, one per edge of the given slope. For each mid-level edge, finds
        /// the last crossing of the start level before it and the first crossing of the end level after it, without
        /// leaving the region between the neighbouring edges.
        /// </summary>
        private double[] Transitions(bool rising, double low_percent, double high_percent)
        {
            var e = Edges;
            var result = new List<double>();
            double lo = Level(low_percent), hi = Level(high_percent);
            for (int k = 0; k < e.Count; k++)
            {
                if (e[k].Rising != rising) continue;
                int left_limit = k > 0 ? e[k - 1].Index : 0;
                int right_limit = k + 1 < e.Count ? e[k + 1].Index : N;
                int i = e[k].Index; // first sample past mid

                double start_level = rising ? lo : hi;
                double end_level = rising ? hi : lo;

                // Backwards to the start level.
                int j = i - 1;
                while (j >= left_limit && (rising ? Y[O + j] > start_level : Y[O + j] < start_level)) j--;
                if (j < left_limit || j + 1 >= N) continue;
                double t0 = Interpolate_Time(j, j + 1, start_level);

                // Forwards to the end level.
                int m = i;
                while (m < right_limit && (rising ? Y[O + m] < end_level : Y[O + m] > end_level)) m++;
                if (m >= right_limit || m == 0) continue;
                double t1 = Interpolate_Time(m - 1, m, end_level);

                if (t1 >= t0) result.Add(t1 - t0);
            }
            return result.ToArray();
        }

        public double Delay
        {
            get
            {
                var e = Edges;
                return e.Count > 0 ? e[0].Time : double.NaN;
            }
        }

        public int Cycles
        {
            get
            {
                var t = Cycle_Edges();
                return Math.Max(0, t.Length - 1);
            }
        }

        // ---------------------------------------------------------------- integrals

        /// <summary>Whole-cycle window: first to last edge of the period slope.</summary>
        private bool Cycle_Window(out double t0, out double t1)
        {
            var t = Cycle_Edges();
            if (t.Length < 2) { t0 = t1 = double.NaN; return false; }
            t0 = t[0]; t1 = t[t.Length - 1];
            return t1 > t0;
        }

        private double Y_At(int a, double t)
        {
            // Linear interpolation inside segment [a, a + 1].
            double xa = X[O + a], xb = X[O + a + 1];
            if (xb == xa) return Y[O + a];
            return Y[O + a] + (Y[O + a + 1] - Y[O + a]) * (t - xa) / (xb - xa);
        }

        private int Segment_Of(double t)
        {
            // Largest a with X[O + a] <= t, clamped to [0, N - 2]. X is sorted.
            int lo = 0, hi = N - 1;
            while (lo < hi)
            {
                int m = (lo + hi + 1) >> 1;
                if (X[O + m] <= t) lo = m; else hi = m - 1;
            }
            return Math.Min(Math.Max(lo, 0), N - 2);
        }

        /// <summary>Trapezoidal integral of y (power 1) or y^2 (power 2) between t0 and t1.</summary>
        private double Integral(double t0, double t1, int power)
        {
            if (N < 2 || !(t1 > t0)) return 0;
            int a = Segment_Of(t0), b = Segment_Of(t1);
            double total = 0;
            for (int s = a; s <= b; s++)
            {
                double xs = Math.Max(X[O + s], t0), xe = Math.Min(X[O + s + 1], t1);
                if (!(xe > xs)) continue;
                double ys = Y_At(s, xs), ye = Y_At(s, xe);
                total += power == 1 ? 0.5 * (ys + ye) * (xe - xs) : 0.5 * (ys * ys + ye * ye) * (xe - xs);
            }
            return total;
        }

        public double Area => N < 2 ? double.NaN : Integral(X[O + 0], X[O + N - 1], 1);

        public double Cyclic_Area => Cycle_Window(out double a, out double b) ? Integral(a, b, 1) : double.NaN;

        public double Cyclic_Mean => Cycle_Window(out double a, out double b) ? Integral(a, b, 1) / (b - a) : double.NaN;

        public double Cyclic_RMS => Cycle_Window(out double a, out double b) ? Math.Sqrt(Math.Max(0, Integral(a, b, 2) / (b - a))) : double.NaN;

        public double Cyclic_Std_Dev
        {
            get
            {
                if (!Cycle_Window(out double a, out double b)) return double.NaN;
                double m = Integral(a, b, 1) / (b - a);
                double ms = Integral(a, b, 2) / (b - a);
                return Math.Sqrt(Math.Max(0, ms - m * m));
            }
        }

        // ---------------------------------------------------------------- median

        public double Median
        {
            get
            {
                if (N == 0) return double.NaN;
                if (N <= 4_000_000)
                {
                    var copy = new double[N];
                    Array.Copy(Y, O, copy, 0, N);
                    if ((N & 1) == 1) return Select(copy, N / 2);
                    double hi = Select(copy, N / 2);
                    double lo = double.NegativeInfinity;
                    for (int i = 0; i < N / 2; i++) if (copy[i] > lo) lo = copy[i]; // left part holds the smaller half
                    return 0.5 * (lo + hi);
                }
                return Histogram_Median();
            }
        }

        /// <summary>Quickselect: returns the k-th smallest value and partitions a around it.</summary>
        private static double Select(double[] a, int k)
        {
            int lo = 0, hi = a.Length - 1;
            var rng = new Random(12345);
            while (lo < hi)
            {
                double pivot = a[lo + rng.Next(hi - lo + 1)];
                int i = lo, j = hi;
                while (i <= j)
                {
                    while (a[i] < pivot) i++;
                    while (a[j] > pivot) j--;
                    if (i <= j) { (a[i], a[j]) = (a[j], a[i]); i++; j--; }
                }
                if (k <= j) hi = j;
                else if (k >= i) lo = i;
                else return a[k];
            }
            return a[k];
        }

        /// <summary>Median of very long records without copying them: 65536-bin histogram, interpolated inside the bin.</summary>
        private double Histogram_Median()
        {
            Basic();
            if (!(max > min)) return min;
            const int Bins = 65536;
            var count = new long[Bins];
            double scale = (Bins - 1) / (max - min);
            for (int i = 0; i < N; i++) count[(int)((Y[O + i] - min) * scale)]++;
            long half = N / 2, acc = 0;
            for (int b = 0; b < Bins; b++)
            {
                if (acc + count[b] > half)
                {
                    double frac = count[b] > 0 ? (half - acc + 0.5) / count[b] : 0.5;
                    return min + (b + frac) / scale;
                }
                acc += count[b];
            }
            return max;
        }

        // ---------------------------------------------------------------- dispatch

        private static Measurement_Result Many(double value, double[] samples) =>
            samples.Length == 0 || double.IsNaN(value) ? Measurement_Result.Invalid : new Measurement_Result(value, samples);

        private static double Average(double[] v)
        {
            if (v.Length == 0) return double.NaN;
            double s = 0;
            for (int i = 0; i < v.Length; i++) s += v[i];
            return s / v.Length;
        }

        private static Measurement_Result Per_Cycle(double[] samples) => Many(Average(samples), samples);

        public Measurement_Result Measure(Measurement_ID id)
        {
            if (N == 0) return Measurement_Result.Invalid;
            switch (id)
            {
                case Measurement_ID.Frequency:
                    {
                        var p = Periods();
                        var f = new double[p.Length];
                        for (int i = 0; i < p.Length; i++) f[i] = p[i] > 0 ? 1.0 / p[i] : double.NaN;
                        return Many(Frequency, f);
                    }
                case Measurement_ID.Period: return Many(Period, Periods());
                case Measurement_ID.Width_Positive: return Per_Cycle(Widths(true));
                case Measurement_ID.Width_Negative: return Per_Cycle(Widths(false));
                case Measurement_ID.Duty_Positive: return Per_Cycle(Duties(true));
                case Measurement_ID.Duty_Negative: return Per_Cycle(Duties(false));
                case Measurement_ID.Rise_10_90: return Per_Cycle(Transitions(true, S.Low_Percent, S.High_Percent));
                case Measurement_ID.Fall_90_10: return Per_Cycle(Transitions(false, S.Low_Percent, S.High_Percent));
                case Measurement_ID.Rise_20_80: return Per_Cycle(Transitions(true, 20, 80));
                case Measurement_ID.Fall_80_20: return Per_Cycle(Transitions(false, 20, 80));
                case Measurement_ID.Slew_Rate_Rise: return Per_Cycle(Slew(true));
                case Measurement_ID.Slew_Rate_Fall: return Per_Cycle(Slew(false));
                case Measurement_ID.Delay: return Measurement_Result.Single(Delay);
                case Measurement_ID.Cycles: return Measurement_Result.Single(Cycles);
                case Measurement_ID.Rising_Edges: return Measurement_Result.Single(Edge_Times(true).Length);
                case Measurement_ID.Falling_Edges: return Measurement_Result.Single(Edge_Times(false).Length);

                case Measurement_ID.Peak_Peak: return Measurement_Result.Single(Maximum - Minimum);
                case Measurement_ID.Amplitude: return Measurement_Result.Single(Amplitude);
                case Measurement_ID.Top: return Measurement_Result.Single(Top);
                case Measurement_ID.Base: return Measurement_Result.Single(Base);
                case Measurement_ID.Maximum: return Measurement_Result.Single(Maximum);
                case Measurement_ID.Minimum: return Measurement_Result.Single(Minimum);
                case Measurement_ID.Mean: return Measurement_Result.Single(Mean);
                case Measurement_ID.Cyclic_Mean: return Measurement_Result.Single(Cyclic_Mean);
                case Measurement_ID.Median: return Measurement_Result.Single(Median);
                case Measurement_ID.RMS: return Measurement_Result.Single(RMS);
                case Measurement_ID.Cyclic_RMS: return Measurement_Result.Single(Cyclic_RMS);
                case Measurement_ID.Std_Dev: return Measurement_Result.Single(Std_Dev);
                case Measurement_ID.Cyclic_Std_Dev: return Measurement_Result.Single(Cyclic_Std_Dev);
                case Measurement_ID.Overshoot_Positive:
                    return Measurement_Result.Single(Amplitude > 0 ? 100.0 * (Maximum - Top) / Amplitude : double.NaN);
                case Measurement_ID.Overshoot_Negative:
                    return Measurement_Result.Single(Amplitude > 0 ? 100.0 * (Base - Minimum) / Amplitude : double.NaN);
                case Measurement_ID.Area: return Measurement_Result.Single(Area);
                case Measurement_ID.Cyclic_Area: return Measurement_Result.Single(Cyclic_Area);
                case Measurement_ID.Points: return Measurement_Result.Single(N);
                default: return Measurement_Result.Invalid;
            }
        }

        private double[] Slew(bool rising)
        {
            var t = Transitions(rising, S.Low_Percent, S.High_Percent);
            double dv = (High_Level - Low_Level) * (rising ? 1 : -1);
            var r = new List<double>(t.Length);
            foreach (double v in t) if (v > 0) r.Add(dv / v);
            return r.ToArray();
        }
    }
}
