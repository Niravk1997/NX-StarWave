using System;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Peak tables for long spectra, in one pass and without copies. The windows used to copy the gated range and run
    /// a LINQ local-maximum search (window-size work per bin) or sort every bin, which takes minutes and gigabytes on a
    /// 250M-bin spectrum. Results are the largest first (ties: lower frequency first).
    /// </summary>
    public static class Peak_Search
    {
        private const int Parallel_Bins = 1 << 20;
        private const int Block = 1 << 18;

        /// <summary>
        /// Local maxima in y[start .. end): a bin is a peak when it is at least the reference level, greater than the
        /// window/2 bins before it and not less than the window/2 bins after it (the rule the peak tables have always
        /// used). Writes up to max indices, largest first, and returns how many.
        /// </summary>
        public static int Find_Peaks(double[] y, int start, int end, int window, double reference, int max, int[] indices)
        {
            start = Math.Max(0, start);
            end = Math.Min(end, y.Length);
            if (end - start < 1 || max < 1) return 0;
            window = Math.Max(1, window - window % 2 + 1);
            int half = window / 2;
            return Top(start, end, max, indices, y, (a, b, keep) =>
            {
                for (int i = a; i < b; i++)
                {
                    double v = y[i];
                    if (!(v >= reference)) continue;
                    bool peak = true;
                    for (int j = Math.Max(start, i - half); j < i && peak; j++) if (!(v > y[j])) peak = false;
                    if (!peak) continue;
                    int stop = Math.Min(end - 1, i + half);
                    for (int j = i + 1; j <= stop && peak; j++) if (!(v >= y[j])) peak = false;
                    if (peak) keep(i);
                }
            });
        }

        /// <summary>The max largest values of y[start .. end), largest first. Returns how many.</summary>
        public static int Find_Highest(double[] y, int start, int end, int max, int[] indices)
        {
            start = Math.Max(0, start);
            end = Math.Min(end, y.Length);
            if (end - start < 1 || max < 1) return 0;
            return Top(start, end, max, indices, y, (a, b, keep) =>
            {
                for (int i = a; i < b; i++) if (!double.IsNaN(y[i])) keep(i);
            });
        }

        // Runs scan over blocks (in parallel when long), keeping the `max` largest y per block, then merges.
        private static int Top(int start, int end, int max, int[] indices, double[] y, Action<int, int, Action<int>> scan)
        {
            int length = end - start;
            int blocks = length >= Parallel_Bins ? (length + Block - 1) / Block : 1;
            var best = new int[blocks][];
            var counts = new int[blocks];
            void Run(int b)
            {
                int a = start + (int)((long)length * b / blocks), e = start + (int)((long)length * (b + 1) / blocks);
                var list = new int[max];
                int n = 0;
                scan(a, e, i => n = Insert(list, n, max, i, y));
                best[b] = list;
                counts[b] = n;
            }
            if (blocks == 1) Run(0);
            else Parallel.For(0, blocks, Run);

            int total = 0;
            for (int b = 0; b < blocks; b++)
                for (int k = 0; k < counts[b]; k++) total = Insert(indices, total, Math.Min(max, indices.Length), best[b][k], y);
            return total;
        }

        // Inserts index i into list (sorted by y descending, then index ascending), keeping at most max entries
        private static int Insert(int[] list, int n, int max, int i, double[] y)
        {
            double v = y[i];
            if (n == max && !Better(v, i, y[list[n - 1]], list[n - 1])) return n;
            int pos = n == max ? n - 1 : n;
            while (pos > 0 && Better(v, i, y[list[pos - 1]], list[pos - 1]))
            {
                list[pos] = list[pos - 1];
                pos--;
            }
            list[pos] = i;
            return n == max ? n : n + 1;
        }

        private static bool Better(double v, int i, double w, int j) => v > w || (v == w && i < j);
    }
}
