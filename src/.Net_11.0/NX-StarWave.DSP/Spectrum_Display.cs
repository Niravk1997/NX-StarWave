using System;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Reduces long traces to what a screen can show, the way a scope draws a long record: a few thousand points
    /// for the visible range, recomputed when the view changes, so a 250M-bin spectrum or a 500M-sample record is
    /// drawn as fast as a short one. Spectra keep the highest bin of each group (a narrow tone or spur never
    /// disappears); waveforms keep the min and max of each group (the envelope).
    /// </summary>
    public static class Spectrum_Display
    {
        /// <summary>Visible points from which the work is split across threads.</summary>
        private const int Parallel_Points = 1 << 20;

        /// <summary>First index i0 and last index i1 to draw for [x_min, x_max], one point beyond each edge (x ascending).</summary>
        public static (int first, int last) Visible_Range(double[] x, int count, double x_min, double x_max)
        {
            if (count <= 0) return (0, -1);
            if (!(x_max > x_min) || double.IsNaN(x_min) || double.IsNaN(x_max)) return (0, count - 1);
            int lo = Lower_Bound(x, count, x_min) - 1;
            int hi = Lower_Bound(x, count, x_max);
            lo = Math.Clamp(lo, 0, count - 1);
            hi = Math.Clamp(hi, 0, count - 1);
            if (hi < lo) hi = lo;
            return (lo, hi);
        }

        // First index with x[i] >= v (count if none)
        private static int Lower_Bound(double[] x, int count, double v)
        {
            int lo = 0, hi = count;
            while (lo < hi)
            {
                int mid = (int)(((long)lo + hi) >> 1);
                if (x[mid] < v) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>
        /// Indices of the largest y in each of `groups` equal parts of [first, last] (all indices when there are no
        /// more than 2 * groups). Returns the number written; indices needs room for 2 * groups + 2.
        /// </summary>
        public static int Peak_Indices(double[] y, int first, int last, int groups, int[] indices)
        {
            int visible = last - first + 1;
            if (visible <= 0) return 0;
            if (visible <= 2 * groups)
            {
                for (int i = 0; i < visible; i++) indices[i] = first + i;
                return visible;
            }
            void Group(int g)
            {
                int a = first + (int)((long)visible * g / groups), b = first + (int)((long)visible * (g + 1) / groups);
                int best = a;
                double max = y[a];
                for (int i = a + 1; i < b; i++)
                {
                    if (y[i] > max) { max = y[i]; best = i; }
                }
                indices[g] = best;
            }
            if (visible >= Parallel_Points) Parallel.For(0, groups, Group);
            else for (int g = 0; g < groups; g++) Group(g);
            return groups;
        }

        /// <summary>
        /// Min/max envelope of y over [first, last] in `groups` parts, in the order they occur, into out_x / out_y
        /// (room for 2 * groups + 2). With a window, y[i] * w(i - window_First) is shown for the samples the FFT
        /// used and 0 elsewhere. Returns the number of points.
        /// </summary>
        public static int Envelope(double[] x, double[] y, int first, int last, int groups, double[] out_x, double[] out_y,
            Window_Shape window = null, int window_First = 0)
        {
            int visible = last - first + 1;
            if (visible <= 0) return 0;
            bool windowed = window != null;
            int w_end = windowed ? window_First + window.Length : 0;

            if (visible <= 2 * groups)
            {
                for (int i = 0; i < visible; i++)
                {
                    int k = first + i;
                    out_x[i] = x[k];
                    out_y[i] = windowed ? Windowed(y, k, window, window_First, w_end) : y[k];
                }
                return visible;
            }

            void Group(int g, double[] scratch)
            {
                int a = first + (int)((long)visible * g / groups), b = first + (int)((long)visible * (g + 1) / groups);
                int i_min = a, i_max = a;
                double min = double.PositiveInfinity, max = double.NegativeInfinity;
                if (!windowed)
                {
                    for (int i = a; i < b; i++)
                    {
                        double v = y[i];
                        if (v < min) { min = v; i_min = i; }
                        if (v > max) { max = v; i_max = i; }
                    }
                }
                else
                {
                    for (int i = a; i < b; )
                    {
                        if (i < window_First || i >= w_end)
                        {
                            if (0 < min) { min = 0; i_min = i; }
                            if (0 > max) { max = 0; i_max = i; }
                            i++;
                            continue;
                        }
                        int len = Math.Min(Math.Min(b, w_end) - i, scratch.Length);
                        var w = scratch.AsSpan(0, len);
                        window.Fill(i - window_First, w);
                        for (int j = 0; j < len; j++)
                        {
                            double v = y[i + j] * w[j];
                            if (v < min) { min = v; i_min = i + j; }
                            if (v > max) { max = v; i_max = i + j; }
                        }
                        i += len;
                    }
                }
                int o = 2 * g;
                int p = Math.Min(i_min, i_max), q = Math.Max(i_min, i_max);
                double vp = p == i_min ? min : max, vq = p == i_min ? max : min;
                out_x[o] = x[p]; out_y[o] = vp;
                out_x[o + 1] = x[q]; out_y[o + 1] = vq;
            }
            if (visible >= Parallel_Points) Parallel.For(0, groups, () => new double[4096], (g, _, s) => { Group(g, s); return s; }, _ => { });
            else
            {
                var s = windowed ? new double[4096] : null;
                for (int g = 0; g < groups; g++) Group(g, s);
            }
            return 2 * groups;
        }

        private static double Windowed(double[] y, int k, Window_Shape window, int w_first, int w_end)
        {
            if (k < w_first || k >= w_end) return 0;
            Span<double> one = stackalloc double[1];
            window.Fill(k - w_first, one);
            return y[k] * one[0];
        }
    }
}
