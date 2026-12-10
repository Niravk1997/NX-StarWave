using System;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>Mean, extremes, RMS and standard deviation of a record (or a gate inside it).</summary>
    public readonly struct Waveform_Statistics
    {
        public double Mean { get; init; }
        public double Max { get; init; }
        public double Min { get; init; }
        public double RMS { get; init; }
        public double Std_Dev { get; init; }
        public int Count { get; init; }
        public double Pk_Pk => Max - Min;

        private const int Block = 1 << 20;

        /// <summary>
        /// One pass over y[start .. start + count) (blocks in parallel for long records), instead of a separate pass for
        /// each of mean, max, min and RMS. The deviation uses per-block mean and spread (Chan's combination), so a large DC
        /// offset doesn't cancel it. NaN samples are skipped.
        /// </summary>
        public static Waveform_Statistics Compute(double[] y, int start, int count)
        {
            if (y == null) return Empty;
            start = Math.Clamp(start, 0, y.Length);
            count = Math.Clamp(count, 0, y.Length - start);
            if (count == 0) return Empty;
            int blocks = (count + Block - 1) / Block;
            var parts = new (long n, double mean, double m2, double sum_sq, double max, double min)[blocks];
            void Run(int b)
            {
                int a = start + b * Block, e = Math.Min(start + count, a + Block);
                long n = 0;
                double mean = 0, m2 = 0, sum_sq = 0, max = double.NegativeInfinity, min = double.PositiveInfinity;
                for (int i = a; i < e; i++)
                {
                    double v = y[i];
                    if (double.IsNaN(v)) continue;
                    n++;
                    double d = v - mean;
                    mean += d / n;
                    m2 += d * (v - mean);
                    sum_sq += v * v;
                    if (v > max) max = v;
                    if (v < min) min = v;
                }
                parts[b] = (n, mean, m2, sum_sq, max, min);
            }
            if (blocks == 1) Run(0);
            else Parallel.For(0, blocks, Run);

            long total = 0;
            double all_mean = 0, all_m2 = 0, all_sq = 0, all_max = double.NegativeInfinity, all_min = double.PositiveInfinity;
            foreach (var p in parts)
            {
                if (p.n == 0) continue;
                long n = total + p.n;
                double d = p.mean - all_mean;
                all_mean += d * p.n / n;
                all_m2 += p.m2 + d * d * total * p.n / n;
                total = n;
                all_sq += p.sum_sq;
                if (p.max > all_max) all_max = p.max;
                if (p.min < all_min) all_min = p.min;
            }
            if (total == 0) return Empty;
            return new Waveform_Statistics
            {
                Count = (int)total,
                Mean = all_mean,
                Max = all_max,
                Min = all_min,
                RMS = Math.Sqrt(all_sq / total),
                Std_Dev = total > 1 ? Math.Sqrt(all_m2 / (total - 1)) : 0,
            };
        }

        public static Waveform_Statistics Empty => new Waveform_Statistics
        {
            Mean = double.NaN, Max = double.NaN, Min = double.NaN, RMS = double.NaN, Std_Dev = double.NaN,
        };
    }

    /// <summary>
    /// Averages records the way a scope's average acquisition mode does, with one buffer whatever the count: the plain
    /// mean of the first N records, then a running average with weight 1/N (each new record counts 1/N). The old code
    /// kept the last N records of both X and Y in 2-D arrays and summed all of them on every record (N x points work and
    /// 2 x N x points memory: 16 GB for 100 averages of a 10M-point record).
    ///
    /// Only Y is averaged: X is the record's time axis. Averaging restarts when the length, the time axis or the count
    /// changes. The result arrays are double-buffered (the graph can draw the previous one). One thread only.
    /// </summary>
    public sealed class Waveform_Averager
    {
        private double[] Acc = Array.Empty<double>();
        private readonly double[][] Output = { Array.Empty<double>(), Array.Empty<double>() };
        private int Slot;
        private int Length = -1, Average_Count;
        private double Key_First_X = double.NaN, Key_Step = double.NaN;

        /// <summary>Records in the average (at most the count once it is reached, it keeps running).</summary>
        public long Count { get; private set; }

        public void Reset() => Count = 0;

        /// <summary>Frees the buffers (averaging turned off or the window closing).</summary>
        public void Release()
        {
            Acc = Array.Empty<double>();
            Output[0] = Output[1] = Array.Empty<double>();
            Length = -1;
            Count = 0;
        }

        /// <summary>Adds y[0 .. count) and returns the averaged record (an array of exactly count values).</summary>
        public double[] Add(double[] x, double[] y, int count, int average_Count)
        {
            if (count < 1) return y;
            average_Count = Math.Max(1, average_Count);
            double first = x != null && x.Length > 0 ? x[0] : 0;
            double step = x != null && x.Length > 1 ? x[1] - x[0] : 0;
            if (count != Length || average_Count != Average_Count || !Same(first, Key_First_X) || !Same(step, Key_Step))
            {
                Length = count;
                Average_Count = average_Count;
                Key_First_X = first;
                Key_Step = step;
                Count = 0;
                if (Acc.Length != count) { Acc = Array.Empty<double>(); Acc = GC.AllocateUninitializedArray<double>(count); }
            }
            Slot ^= 1;
            if (Output[Slot].Length != count) { Output[Slot] = Array.Empty<double>(); Output[Slot] = GC.AllocateUninitializedArray<double>(count); }
            var output = Output[Slot];
            var acc = Acc;
            bool first_record = Count == 0;
            double weight = 1.0 / Math.Min(Count + 1, average_Count);
            const int Block = 1 << 18;
            void Run(int b)
            {
                int a = b * Block, e = Math.Min(count, a + Block);
                if (first_record)
                {
                    Array.Copy(y, a, acc, a, e - a);
                }
                else
                {
                    for (int i = a; i < e; i++) acc[i] += (y[i] - acc[i]) * weight;
                }
                Array.Copy(acc, a, output, a, e - a);
            }
            int blocks = (count + Block - 1) / Block;
            if (blocks == 1) Run(0);
            else Parallel.For(0, blocks, Run);
            Count++;
            return output;
        }

        // Time axes match to a part in 1e9 of the step (records from the same timebase)
        private static bool Same(double a, double b) => a == b || Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b));
    }
}
