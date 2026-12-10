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

        // ---------- gate indices by binary search ----------
        {
            var x = Enumerable.Range(0, 100).Select(i => (double)i).ToArray();
            int first = Spectrum_Display.Lower_Bound(x, 100, 10.5), stop = Spectrum_Display.Lower_Bound(x, 100, 20);
            Check("gate search: first sample at/after start, last before stop", first == 11 && stop - 1 == 19 && Spectrum_Display.Lower_Bound(x, 100, 1e9) == 100);
        }
    }

    // RMS difference from the noiseless sine
    static double Noise(double[] y)
    {
        double s = 0;
        for (int i = 0; i < y.Length; i++) { double d = y[i] - Math.Sin(i * 0.01); s += d * d; }
        return Math.Sqrt(s / y.Length);
    }
}
