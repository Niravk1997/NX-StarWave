using System;
using System.Threading;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Histogram of waveform samples, the way a scope's histogram works: counts in bins, never the samples.
    ///
    /// The histogram windows used MathNet's Histogram, which builds a Bucket object per bin and places every sample with
    /// a binary search. Worse, the continuous mode kept every sample ever received (growing without limit: 4.8 GB after a
    /// minute of 1M-point records at 10 per second) and rebuilt the histogram from all of them on every record.
    ///
    /// Single record (Compute): exact counts over [min, max] in two parallel passes, same buckets as MathNet
    /// (equal width, a value on a boundary counts in the lower bucket, the minimum in the first).
    ///
    /// Continuous (Accumulate): each record is counted into 2^20 fine bins whose range doubles (merging bin pairs, so no
    /// count is lost) when a sample falls outside it. The display buckets span the exact minimum and maximum of all data
    /// and are filled from the fine bins: the only approximation is where a fine bin (at least a million times narrower
    /// than the range) straddles a bucket edge. Memory is 8 MB whatever the run time; work per record is one pass.
    /// </summary>
    public sealed class Waveform_Histogram
    {
        public const int Fine_Bins = 1 << 20;
        private const int Block = 1 << 18;

        /// <summary>Count per bucket (a new array per result, so a graph can keep drawing the previous one).</summary>
        public double[] Counts { get; private set; } = Array.Empty<double>();
        /// <summary>Lower edge of each bucket.</summary>
        public double[] Lower_Bounds { get; private set; } = Array.Empty<double>();
        public int Buckets => Counts.Length;
        public double Lower { get; private set; } = double.NaN;
        public double Upper { get; private set; } = double.NaN;
        public double Width { get; private set; }
        /// <summary>Samples counted (all records in continuous mode).</summary>
        public long Data_Count { get; private set; }
        public double Mean { get; private set; } = double.NaN;
        public double Std_Dev { get; private set; } = double.NaN;
        /// <summary>Records in the continuous histogram.</summary>
        public long Records { get; private set; }

        // Continuous state
        private long[] Fine = Array.Empty<long>();
        private double Fine_Lower, Fine_Width;
        private double All_Min = double.PositiveInfinity, All_Max = double.NegativeInfinity;
        private double All_Mean, All_M2;

        /// <summary>Clears the continuous histogram.</summary>
        public void Reset()
        {
            if (Fine.Length > 0) Array.Clear(Fine);
            Fine_Width = 0;
            All_Min = double.PositiveInfinity;
            All_Max = double.NegativeInfinity;
            All_Mean = All_M2 = 0;
            Data_Count = 0;
            Records = 0;
        }

        /// <summary>Frees the fine bins (continuous mode off, window closing).</summary>
        public void Release()
        {
            Fine = Array.Empty<long>();
            Reset();
        }

        // ---------------------------------------------------------------- single record

        /// <summary>Exact histogram of y[0 .. count) in `buckets` equal buckets from its minimum to its maximum.</summary>
        public void Compute(double[] y, int count, int buckets)
        {
            buckets = Math.Max(1, buckets);
            count = Math.Clamp(count, 0, y?.Length ?? 0);
            var stats = Waveform_Statistics.Compute(y, 0, count);
            Data_Count = stats.Count;
            Mean = stats.Mean;
            Std_Dev = stats.Std_Dev;
            Set_Buckets(stats.Min, stats.Max, buckets);
            var counts = Counts;
            if (stats.Count == 0) return;

            double lower = Lower, width = Width;
            int blocks = (count + Block - 1) / Block;
            if (blocks == 1)
            {
                var local = new long[buckets];
                Count_Range(y, 0, count, lower, width, local);
                for (int k = 0; k < buckets; k++) counts[k] = local[k];
                return;
            }
            var totals = new long[buckets];
            Parallel.For(0, blocks, () => new long[buckets], (b, _, local) =>
            {
                Count_Range(y, b * Block, Math.Min(count, (b + 1) * Block), lower, width, local);
                return local;
            }, local => { lock (totals) for (int k = 0; k < local.Length; k++) totals[k] += local[k]; });
            for (int k = 0; k < buckets; k++) counts[k] = totals[k];
        }

        private static void Count_Range(double[] y, int a, int e, double lower, double width, long[] local)
        {
            int last = local.Length - 1;
            for (int i = a; i < e; i++)
            {
                double v = y[i];
                if (double.IsNaN(v)) continue;
                local[Bucket_Of(v, lower, width, last)]++;
            }
        }

        // (lower + k*w, lower + (k+1)*w]: a value on an edge counts in the lower bucket, as MathNet does
        private static int Bucket_Of(double v, double lower, double width, int last)
        {
            if (!(width > 0)) return 0;
            double k = Math.Ceiling((v - lower) / width) - 1;
            return k <= 0 ? 0 : k >= last ? last : (int)k;
        }

        private void Set_Buckets(double min, double max, int buckets)
        {
            Counts = new double[buckets];
            Lower_Bounds = new double[buckets];
            if (double.IsNaN(min))
            {
                Lower = Upper = double.NaN;
                Width = 0;
                return;
            }
            Lower = min;
            Upper = max;
            Width = (max - min) / buckets;
            for (int k = 0; k < buckets; k++) Lower_Bounds[k] = min + k * Width;
        }

        // ---------------------------------------------------------------- continuous

        /// <summary>Adds y[0 .. count) to the continuous histogram and refreshes Counts for `buckets` buckets.</summary>
        public void Accumulate(double[] y, int count, int buckets)
        {
            buckets = Math.Max(1, buckets);
            count = Math.Clamp(count, 0, y?.Length ?? 0);
            var stats = Waveform_Statistics.Compute(y, 0, count);
            if (stats.Count > 0)
            {
                if (Fine.Length != Fine_Bins) { Fine = new long[Fine_Bins]; Fine_Width = 0; }
                Cover(stats.Min, stats.Max);

                double lower = Fine_Lower, inv = 1.0 / Fine_Width;
                var fine = Fine;
                int blocks = (count + Block - 1) / Block;
                if (blocks == 1)
                {
                    for (int i = 0; i < count; i++)
                    {
                        double v = y[i];
                        if (double.IsNaN(v)) continue;
                        fine[Fine_Index(v, lower, inv)]++;
                    }
                }
                else
                {
                    Parallel.For(0, blocks, b =>
                    {
                        int e = Math.Min(count, (b + 1) * Block);
                        for (int i = b * Block; i < e; i++)
                        {
                            double v = y[i];
                            if (double.IsNaN(v)) continue;
                            Interlocked.Increment(ref fine[Fine_Index(v, lower, inv)]);
                        }
                    });
                }

                // Running mean / deviation of all samples (Chan's combination)
                long n = Data_Count + stats.Count;
                double d = stats.Mean - All_Mean;
                double m2_record = stats.Std_Dev * stats.Std_Dev * (stats.Count - 1);
                All_M2 += m2_record + d * d * Data_Count * stats.Count / n;
                All_Mean += d * stats.Count / n;
                Data_Count = n;
                All_Min = Math.Min(All_Min, stats.Min);
                All_Max = Math.Max(All_Max, stats.Max);
                Records++;
            }
            Mean = Data_Count > 0 ? All_Mean : double.NaN;
            Std_Dev = Data_Count > 1 ? Math.Sqrt(All_M2 / (Data_Count - 1)) : (Data_Count == 1 ? 0 : double.NaN);
            Project(buckets);
        }

        private static int Fine_Index(double v, double lower, double inv)
        {
            double k = (v - lower) * inv;
            return k <= 0 ? 0 : k >= Fine_Bins - 1 ? Fine_Bins - 1 : (int)k;
        }

        // Makes the fine range cover [min, max], doubling it (merging pairs of bins) as needed
        private void Cover(double min, double max)
        {
            if (Fine_Width == 0)
            {
                double span = max - min;
                double pad = span > 0 ? span * 1e-6 : Math.Max(Math.Abs(min) * 1e-9, 1e-15);
                Fine_Lower = min - pad;
                Fine_Width = (span + 2 * pad) / Fine_Bins;
                return;
            }
            while (min < Fine_Lower || max >= Fine_Lower + Fine_Width * Fine_Bins)
            {
                var fine = Fine;
                int half = Fine_Bins / 2;
                if (min < Fine_Lower)
                {
                    // grow downwards: the old range becomes the upper half (walk down so no pair is overwritten before it is read)
                    for (int i = half - 1; i >= 0; i--) fine[half + i] = fine[2 * i] + fine[2 * i + 1];
                    Array.Clear(fine, 0, half);
                    Fine_Lower -= Fine_Width * Fine_Bins;
                }
                else
                {
                    // grow upwards: the old range becomes the lower half
                    for (int i = 0; i < half; i++) fine[i] = fine[2 * i] + fine[2 * i + 1];
                    Array.Clear(fine, half, half);
                }
                Fine_Width *= 2;
            }
        }

        // Fills the display buckets over [All_Min, All_Max] from the fine bins
        private void Project(int buckets)
        {
            if (Data_Count == 0)
            {
                Set_Buckets(double.NaN, double.NaN, buckets);
                return;
            }
            Set_Buckets(All_Min, All_Max, buckets);
            var counts = Counts;
            var fine = Fine;
            double lower = Lower, width = Width;
            int last = buckets - 1;
            for (int j = 0; j < fine.Length; j++)
            {
                long c = fine[j];
                if (c == 0) continue;
                double center = Fine_Lower + (j + 0.5) * Fine_Width;
                center = Math.Clamp(center, All_Min, All_Max);
                counts[Bucket_Of(center, lower, width, last)] += c;
            }
        }
    }
}
