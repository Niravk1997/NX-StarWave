using Auto_Measurements;
using NX_StarWave.Signal_Processing;

/// <summary>Checks of the shared code behind the waveform (YT, multi-channel, XY, Anytime) windows.</summary>
static class Waveform_Tests
{
    static bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

    public static void Run(Checker Check)
    {
        // ---------- one-pass statistics ----------
        {
            var rng = new Random(4);
            int n = 3_000_123;
            var y = new double[n];
            for (int i = 0; i < n; i++) y[i] = 1000 + Math.Sin(i * 1e-3) + 0.01 * (rng.NextDouble() - 0.5); // big DC offset
            var s = Waveform_Statistics.Compute(y, 0, n);
            double mean = y.Average(), max = y.Max(), min = y.Min();
            double rms = Math.Sqrt(y.Sum(v => v * v) / n);
            double sd = Math.Sqrt(y.Sum(v => (v - mean) * (v - mean)) / (n - 1));
            Check("statistics in one parallel pass match separate passes (3M points, 1 kV offset)",
                Near(s.Mean, mean, 1e-9) && s.Max == max && s.Min == min && Near(s.RMS, rms, 1e-9) && Near(s.Std_Dev, sd, 1e-9) && s.Count == n,
                $"sdev {s.Std_Dev:F9} vs {sd:F9}");
            var g = Waveform_Statistics.Compute(y, 1000, 500);
            var part = y.Skip(1000).Take(500).ToArray();
            Check("statistics of a gate inside the record", Near(g.Mean, part.Average(), 1e-9) && g.Max == part.Max() && g.Count == 500);
            Check("statistics of nothing are NaN", double.IsNaN(Waveform_Statistics.Compute(y, n, 10).Mean));
        }

        // ---------- scope averaging ----------
        {
            int n = 1000;
            var x = Enumerable.Range(0, n).Select(i => i * 1e-6).ToArray();
            var avg = new Waveform_Averager();
            var rng = new Random(5);
            double[] last = null;
            double single_noise = 0;
            for (int k = 0; k < 64; k++)
            {
                var y = Enumerable.Range(0, n).Select(i => Math.Sin(i * 0.01) + (rng.NextDouble() - 0.5)).ToArray();
                if (k == 0) single_noise = Noise(y);
                last = avg.Add(x, y, n, 64);
            }
            double avg_noise = Noise(last);
            Check("averaging 64 records: noise down ~8x, signal kept", avg.Count == 64 && avg_noise < single_noise / 6 && avg_noise > single_noise / 11,
                $"noise {single_noise:F3} -> {avg_noise:F4}");

            var a2 = new Waveform_Averager();
            var r1 = a2.Add(x, Enumerable.Repeat(1.0, n).ToArray(), n, 4);
            var r2 = a2.Add(x, Enumerable.Repeat(3.0, n).ToArray(), n, 4);
            Check("first records: plain mean; results double-buffered", r1[0] == 1 && r2[0] == 2 && !ReferenceEquals(r1, r2));
            var x2 = Enumerable.Range(0, n).Select(i => i * 2e-6).ToArray();
            var r3 = a2.Add(x2, Enumerable.Repeat(5.0, n).ToArray(), n, 4);
            Check("new timebase restarts the average", r3[0] == 5 && a2.Count == 1);
            for (int k = 0; k < 10; k++) a2.Add(x2, Enumerable.Repeat(5.0, n).ToArray(), n, 4);
            var r4 = a2.Add(x2, Enumerable.Repeat(9.0, n).ToArray(), n, 4);
            Check("after the count is reached each record weighs 1/N (running average)", Near(r4[0], 5 + 4.0 / 4, 1e-12), $"{r4[0]}");
        }

        // ---------- analyzer on a gate in place = analyzer on a copy ----------
        {
            int n = 20000;
            var x = Enumerable.Range(0, n).Select(i => i * 1e-6).ToArray();
            var y = x.Select(t => Math.Sin(2 * Math.PI * 1e3 * t) + (t > 0.01 ? 0.5 : 0)).ToArray();
            int start = 3000, count = 9000;
            var gx = x.Skip(start).Take(count).ToArray();
            var gy = y.Skip(start).Take(count).ToArray();
            var a = new Waveform_Analyzer(x, y, start, count);
            var b = new Waveform_Analyzer(gx, gy, count);
            bool same = true;
            foreach (var id in new[] { Measurement_ID.Frequency, Measurement_ID.Mean, Measurement_ID.Amplitude, Measurement_ID.Rise_10_90, Measurement_ID.Median })
            {
                var ra = a.Measure(id); var rb = b.Measure(id);
                if (ra.Is_Valid != rb.Is_Valid || (ra.Is_Valid && !Near(ra.Value, rb.Value, 1e-12 * Math.Max(1, Math.Abs(rb.Value))))) same = false;
            }
            Check("gated measurements in place give the same results as on a copy of the gate", same);
        }

        // ---------- histograms ----------
        {
            var rng = new Random(6);
            // random data plus values exactly on bucket edges (integers with 10 buckets over 0..10)
            var y = Enumerable.Range(0, 200_000).Select(_ => Gaussian(rng)).Concat(Enumerable.Range(0, 11).Select(i => (double)i)).ToArray();
            var edges = Enumerable.Range(0, 11).Select(i => (double)i).ToArray();
            bool all_same = true;
            foreach (var (data, buckets) in new[] { (y, 50), (y, 1), (y, 777), (edges, 10) })
            {
                var h = new Waveform_Histogram();
                h.Compute(data, data.Length, buckets);
                var mn = new MathNet.Numerics.Statistics.Histogram(data, buckets);
                for (int k = 0; k < buckets; k++) if (h.Counts[k] != mn[k].Count) all_same = false;
                if (h.Data_Count != (long)mn.DataCount) all_same = false;
            }
            Check("histogram counts identical to MathNet's (incl. values on bucket edges)", all_same);

            // Continuous: 40 records whose range keeps growing in both directions, vs an exact histogram of all of them
            var h2 = new Waveform_Histogram();
            var all = new List<double>();
            for (int r = 0; r < 40; r++)
            {
                double scale = 1 + r * 0.25, offset = (r % 3 - 1) * r * 0.1;
                var rec = Enumerable.Range(0, 50_000).Select(_ => offset + scale * Gaussian(rng)).ToArray();
                all.AddRange(rec);
                h2.Accumulate(rec, rec.Length, 100);
            }
            var exact = new MathNet.Numerics.Statistics.Histogram(all, 100);
            double diff = 0;
            for (int k = 0; k < 100; k++) diff += Math.Abs(h2.Counts[k] - exact[k].Count);
            double mean = all.Average(), sd = Math.Sqrt(all.Sum(v => (v - mean) * (v - mean)) / (all.Count - 1));
            Check("continuous histogram of 2M samples in 8 MB matches the exact one (under 0.01% of samples in a neighbouring bucket)",
                h2.Data_Count == all.Count && h2.Lower == all.Min() && h2.Upper == all.Max() && diff / 2 / all.Count < 1e-4
                && Near(h2.Mean, mean, 1e-9) && Near(h2.Std_Dev, sd, 1e-9) && h2.Records == 40,
                $"{diff / 2} of {all.Count:N0} samples counted in a neighbouring bucket");
            h2.Accumulate(new double[0], 0, 20);
            Check("continuous histogram re-buckets without the samples (bucket count changed to 20)", h2.Buckets == 20 && h2.Counts.Sum() == all.Count);
            h2.Reset();
            h2.Accumulate(new[] { 1.0, 2.0, 3.0 }, 3, 3);
            Check("reset starts over", h2.Data_Count == 3 && h2.Counts.SequenceEqual(new double[] { 1, 1, 1 }));
            var flat = new Waveform_Histogram();
            flat.Compute(Enumerable.Repeat(2.5, 1000).ToArray(), 1000, 10);
            Check("constant signal: every sample in the first bucket", flat.Counts[0] == 1000 && flat.Width == 0);

            // A 20M-point record: time and no per-sample allocations
            var big = new double[20_000_000];
            System.Threading.Tasks.Parallel.For(0, 20, c => { var r = new Random(c); for (int i = c * 1_000_000; i < (c + 1) * 1_000_000; i++) big[i] = Gaussian(r); });
            var h3 = new Waveform_Histogram();
            h3.Compute(big, big.Length, 100);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long before = GC.GetTotalAllocatedBytes(true);
            h3.Compute(big, big.Length, 100);
            double ms = sw.Elapsed.TotalMilliseconds;
            long bytes = GC.GetTotalAllocatedBytes(true) - before;
            var h4 = new Waveform_Histogram();
            for (int k = 0; k < 3; k++) h4.Accumulate(big, big.Length, 100);
            Check("20M-point record: counted in one pass, no per-sample memory", h3.Data_Count == 20_000_000 && bytes < 1 << 20 && h4.Data_Count == 60_000_000,
                $"{ms:F0} ms, {bytes / 1024} KB allocated");
        }

        // ---------- gate indices by binary search ----------
        {
            var x = Enumerable.Range(0, 100).Select(i => (double)i).ToArray();
            int first = Spectrum_Display.Lower_Bound(x, 100, 10.5), stop = Spectrum_Display.Lower_Bound(x, 100, 20);
            Check("gate search: first sample at/after start, last before stop", first == 11 && stop - 1 == 19 && Spectrum_Display.Lower_Bound(x, 100, 1e9) == 100);
        }
    }

    static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    // RMS difference from the noiseless sine
    static double Noise(double[] y)
    {
        double s = 0;
        for (int i = 0; i < y.Length; i++) { double d = y[i] - Math.Sin(i * 0.01); s += d * d; }
        return Math.Sqrt(s / y.Length);
    }
}
