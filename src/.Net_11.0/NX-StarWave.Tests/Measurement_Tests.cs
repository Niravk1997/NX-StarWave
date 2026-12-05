using Auto_Measurements;
using Microsoft.Data.Sqlite;
using NX_StarWave.Misc;
using System.Globalization;

/// <summary>Checks of Auto_Measurements/Engine against signals with known answers, plus the user's recorded SQLite file.</summary>
public delegate void Checker(string name, bool ok, string detail = "");

static class Measurement_Tests
{
    public static void Run(Checker Check, string sqlite_path)
    {
        bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;
        double Rel(double a, double b) => Math.Abs(a - b) / Math.Abs(b);
        var rng = new Random(7);
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());

        // A 2 GS/s, 500-point record like the uploaded file, 8-bit quantised (4 mV LSB) with noise.
        (double[] x, double[] y) Sine(double f, double amp, double offset, double phase, double noise, int n = 500, double dt = 0.5e-9, double lsb = 0.004)
        {
            var x = new double[n]; var y = new double[n];
            for (int i = 0; i < n; i++)
            {
                x[i] = -n / 2 * dt + i * dt;
                double v = offset + amp * Math.Sin(2 * Math.PI * f * x[i] + phase) + noise * Gauss();
                y[i] = lsb > 0 ? Math.Round(v / lsb) * lsb : v;
            }
            return (x, y);
        }

        // ---------- frequency / period on sines ----------
        {
            double worst_new = 0, worst_old = 0;
            for (int k = 0; k < 200; k++)
            {
                var (x, y) = Sine(100e6, 0.17, 0, rng.NextDouble() * 2 * Math.PI, 0.003);
                double f_new = new Waveform_Analyzer(x, y, x.Length).Frequency;
                double p_old = Legacy.Period(x, y, x.Length, y.Max(), y.Min());
                worst_new = Math.Max(worst_new, Rel(f_new, 100e6));
                worst_old = Math.Max(worst_old, Rel(1 / p_old, 100e6));
            }
            Check("100 MHz sine, 8-bit + noise, 200 records: worst frequency error < 0.1%", worst_new < 1e-3,
                $"new {worst_new * 100:F4}%, old {worst_old * 100:F3}%");
        }
        {
            // 7.3 MHz: not a whole number of samples per cycle, so old results snapped to the 0.5 ns grid.
            var (x, y) = Sine(7.3e6, 1, 0, 0.4, 0, n: 2000, lsb: 0);
            double f = new Waveform_Analyzer(x, y, x.Length).Frequency;
            Check("non-integer samples per cycle: frequency within 10 ppm", Rel(f, 7.3e6) < 1e-5, $"{f / 1e6:F6} MHz");
        }
        {
            // Record starts above mid and holds only two rising edges: old code counted sample 0 as an edge.
            var (x, y) = Sine(5e6, 1, 0, Math.PI / 2, 0, n: 500, dt: 1e-9, lsb: 0); // 2.5 cycles, starts at the peak
            double p_old = Legacy.Period(x, y, x.Length, y.Max(), y.Min());
            double p_new = new Waveform_Analyzer(x, y, x.Length).Period;
            Check("record starting above mid: no fake edge at sample 0", Rel(p_new, 200e-9) < 1e-4,
                $"new {p_new * 1e9:F3} ns, old {p_old * 1e9:F3} ns, true 200 ns");
        }
        {
            // Slow, noisy square wave: noise crosses the mid level several times per edge.
            int n = 20000; double dt = 1e-9;
            var x = new double[n]; var y = new double[n];
            for (int i = 0; i < n; i++)
            {
                x[i] = i * dt;
                double t = (x[i] + 0.3e-6) % 2e-6; // 500 kHz
                double ideal = t < 1e-6 ? 1 : 0;
                // 100 ns linear edges
                double tr = t < 1e-6 ? Math.Min(1, t / 100e-9) : Math.Max(0, 1 - (t - 1e-6) / 100e-9);
                y[i] = tr + 0.03 * Gauss();
            }
            double f_new = new Waveform_Analyzer(x, y, n).Frequency;
            double f_old = 1 / Legacy.Period(x, y, n, y.Max(), y.Min());
            Check("noisy square wave: hysteresis rejects noise crossings", Rel(f_new, 500e3) < 1e-3,
                $"new {f_new / 1e3:F2} kHz, old {f_old / 1e3:F1} kHz");
        }

        // ---------- pulse measurements ----------
        {
            // 1 MHz, 30% duty, 0..1 V, 20 ns linear edges, +10% overshoot spike after each rising edge, 10 GS/s.
            int n = 50000; double dt = 0.1e-9, period = 1e-6, rise = 20e-9;
            var x = new double[n]; var y = new double[n];
            for (int i = 0; i < n; i++)
            {
                x[i] = i * dt;
                double t = (x[i] + 0.25e-6) % period;
                double v;
                if (t < rise) v = t / rise;
                else if (t < 0.3e-6) v = 1 + (t < rise + 5e-9 ? 0.1 : 0);
                else if (t < 0.3e-6 + rise) v = 1 - (t - 0.3e-6) / rise;
                else v = 0;
                y[i] = v;
            }
            var a = new Waveform_Analyzer(x, y, n);
            double duty = a.Measure(Measurement_ID.Duty_Positive).Value;
            double rt = a.Measure(Measurement_ID.Rise_10_90).Value;
            double ft = a.Measure(Measurement_ID.Fall_90_10).Value;
            double w = a.Measure(Measurement_ID.Width_Positive).Value;
            double ovs = a.Measure(Measurement_ID.Overshoot_Positive).Value;
            Check("pulse: Top/Base from histogram ignore the overshoot", Near(a.Top, 1, 1e-4) && Near(a.Base, 0, 1e-4), $"top {a.Top}, base {a.Base}");
            Check("pulse: positive duty 30%", Near(duty, 30, 0.01), $"{duty:F4}%");
            Check("pulse: width+ 300 ns", Near(w, 300e-9, 0.1e-9), $"{w * 1e9:F3} ns");
            Check("pulse: rise 10-90 = 16 ns, fall 90-10 = 16 ns", Near(rt, 16e-9, 0.05e-9) && Near(ft, 16e-9, 0.05e-9), $"rise {rt * 1e9:F3} ns, fall {ft * 1e9:F3} ns");
            Check("pulse: overshoot+ 10%", Near(ovs, 10, 0.01), $"{ovs:F3}%");
            double slew = a.Measure(Measurement_ID.Slew_Rate_Rise).Value;
            Check("pulse: slew rate = 0.8 V / 16 ns", Rel(slew, 0.8 / 16e-9) < 1e-3, $"{slew:E3} V/s");
            var p = a.Measure(Measurement_ID.Period);
            Check("pulse: per-cycle periods all 1 us", p.Samples.Length == 4 && p.Samples.All(v => Near(v, 1e-6, 1e-12)), $"{p.Samples.Length} cycles");
        }

        // ---------- vertical measurements ----------
        {
            var (x, y) = Sine(1e6, 2, 0.5, 0.3, 0, n: 10000, dt: 1e-9, lsb: 0); // 10 cycles + offset
            var a = new Waveform_Analyzer(x, y, x.Length);
            Check("sine: Top/Base fall back to Max/Min (no flat levels)", a.Top == a.Maximum && a.Base == a.Minimum);
            Check("sine: cyclic mean = DC offset", Near(a.Cyclic_Mean, 0.5, 1e-4), $"{a.Cyclic_Mean:F6}");
            Check("sine: cyclic std dev = A/sqrt2", Near(a.Cyclic_Std_Dev, 2 / Math.Sqrt(2), 1e-4), $"{a.Cyclic_Std_Dev:F6}");
            Check("sine: cyclic RMS = sqrt(dc^2 + A^2/2)", Near(a.Cyclic_RMS, Math.Sqrt(0.25 + 2), 1e-4), $"{a.Cyclic_RMS:F6}");
            Check("sine: cycles = 9 (10 rising edges)", a.Cycles == 9, a.Cycles.ToString());

            var sorted = y.OrderBy(v => v).ToArray();
            double median = 0.5 * (sorted[y.Length / 2 - 1] + sorted[y.Length / 2]);
            Check("median matches sort", a.Median == median, $"{a.Median} vs {median}");

            double mean = y.Average();
            double sdev = Math.Sqrt(y.Sum(v => (v - mean) * (v - mean)) / (y.Length - 1));
            Check("mean / std dev match direct formulas", Near(a.Mean, mean, 1e-12) && Near(a.Std_Dev, sdev, 1e-12));
        }
        {
            var x = Enumerable.Range(0, 1001).Select(i => i * 1e-6).ToArray();
            var y = Enumerable.Repeat(2.5, 1001).ToArray();
            var a = new Waveform_Analyzer(x, y, x.Length);
            Check("DC: area = V x T, no edges, frequency invalid", Near(a.Area, 2.5e-3, 1e-15) && a.Edges.Count == 0 && !a.Measure(Measurement_ID.Frequency).Is_Valid);
        }
        {
            var s = new Running_Statistics();
            var v = Enumerable.Range(0, 1000).Select(i => Math.Sin(i) * 3 + 1e6).ToArray();
            s.Add(v);
            double m = v.Average(), sd = Math.Sqrt(v.Sum(q => (q - m) * (q - m)) / (v.Length - 1));
            Check("running statistics match two-pass formulas (large offset)", Near(s.Mean, m, 1e-6) && Near(s.Std_Dev, sd, 1e-9 * sd) && s.Min == v.Min() && s.Max == v.Max() && s.Count == 1000, $"mean {s.Mean - m:E1}, sdev {s.Std_Dev - sd:E1}");
        }
        {
            var t = new Helpful_Functions().Sample_Times(-125e-9, 125e-9, 500);
            Check("Sample_Times spacing = (stop - start) / N", Near(t[1] - t[0], 0.5e-9, 1e-21) && Near(t[499], 124.5e-9, 1e-18));
        }

        // ---------- the uploaded recording ----------
        if (sqlite_path == null || !File.Exists(sqlite_path))
        {
            Console.WriteLine("SKIP  SQLite recording (pass --sqlite <file> to include it)");
            return;
        }
        Recording(Check, sqlite_path);
    }

    static void Recording(Checker Check, string path)
    {
        var helpers = new Helpful_Functions();
        var per_channel = new List<(string ch, List<double> f_new, List<double> f_old_linspace, List<double> f_old_fixed_axis, Running_Statistics cycles, List<double> pp, List<double> rms)>();
        for (int c = 0; c < 4; c++) per_channel.Add(("CH" + (c + 1), new(), new(), new(), new(), new(), new()));

        using (var con = new SqliteConnection("Data Source=" + path + ";Mode=ReadOnly"))
        {
            con.Open();
            var cmd = con.CreateCommand();
            cmd.CommandText = "select Data_Points, CH1_Start_Time, CH1_Stop_Time, CH1_YValues, CH2_Start_Time, CH2_Stop_Time, CH2_YValues, CH3_Start_Time, CH3_Stop_Time, CH3_YValues, CH4_Start_Time, CH4_Stop_Time, CH4_YValues from Waveforms";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                int n = r.GetInt32(0);
                for (int c = 0; c < 4; c++)
                {
                    double start = r.GetDouble(1 + 3 * c), stop = r.GetDouble(2 + 3 * c);
                    double[] y = r.GetString(3 + 3 * c).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                    n = Math.Min(n, y.Length);
                    double[] x_fixed = helpers.Sample_Times(start, stop, n);
                    double[] x_linspace = helpers.Linspace(start, stop, n);

                    var a = new Waveform_Analyzer(x_fixed, y, n);
                    var fr = a.Measure(Measurement_ID.Frequency);
                    var pc = per_channel[c];
                    if (fr.Is_Valid) { pc.f_new.Add(fr.Value); pc.cycles.Add(fr.Samples); }
                    double po = Legacy.Period(x_linspace, y, n, y.Max(), y.Min());
                    if (po > 0) pc.f_old_linspace.Add(1 / po);
                    double pf = Legacy.Period(x_fixed, y, n, y.Max(), y.Min());
                    if (pf > 0) pc.f_old_fixed_axis.Add(1 / pf);
                    pc.pp.Add(a.Maximum - a.Minimum);
                    pc.rms.Add(a.RMS);
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine("  Sine_100MHz_All_CH.sqlite - frequency per record (MHz)");
        Console.WriteLine("  ch   | records | old: mean     min       max      | new: mean      min       max      sdev    | per-cycle sdev | Pk-Pk    RMS");
        foreach (var pc in per_channel)
        {
            var o = pc.f_old_linspace; var nw = pc.f_new;
            double sd = Math.Sqrt(nw.Sum(v => (v - nw.Average()) * (v - nw.Average())) / (nw.Count - 1));
            Console.WriteLine($"  {pc.ch}  | {nw.Count,7} | {o.Average() / 1e6,9:F4} {o.Min() / 1e6,9:F4} {o.Max() / 1e6,9:F4} | {nw.Average() / 1e6,10:F5} {nw.Min() / 1e6,9:F4} {nw.Max() / 1e6,9:F4} {sd / 1e6,7:F4} | {pc.cycles.Std_Dev / 1e6,8:F3} MHz   | {pc.pp.Average():F4} V {pc.rms.Average():F4} V");
        }
        Console.WriteLine();

        foreach (var pc in per_channel)
        {
            double mean = pc.f_new.Average();
            double sd = Math.Sqrt(pc.f_new.Sum(v => (v - mean) * (v - mean)) / (pc.f_new.Count - 1));
            double worst = pc.f_new.Max(v => Math.Abs(v - 100e6)) / 100e6;
            // A few records contain a timing jump of about one sample (visible as one ~9.5 ns cycle on the clean CH1), so
            // a single record can legitimately be off by ~0.25%; the old code was off by up to 32%.
            Check($"recording {pc.ch}: mean within 50 ppm, record sdev < 0.03%, worst record < 0.3%",
                Math.Abs(mean - 100e6) / 100e6 < 50e-6 && sd / 100e6 < 3e-4 && worst < 3e-3,
                $"mean {mean / 1e6:F5} MHz, sdev {sd / 100e6 * 100:F4}%, worst {worst * 100:F3}%");
        }
        double old_worst = per_channel.Max(pc => pc.f_old_linspace.Max(v => Math.Abs(v - 100e6)) / 100e6);
        double old_mean_err = per_channel.Average(pc => (pc.f_old_linspace.Average() - 100e6) / 100e6);
        Check("recording: old algorithm reproduces the reported problem (outliers)", old_worst > 0.05, $"old worst {old_worst * 100:F1}%, old mean bias {old_mean_err * 100:F3}%");
    }
}

/// <summary>The original Period() from Auto_Measurements, verbatim in behaviour, for comparison.</summary>
static class Legacy
{
    public static double Period(double[] X, double[] Y, int N, double Max, double Min)
    {
        double mid = (Max + Min) / 2.0;
        bool below = true;
        var zc = new List<double>();
        for (int i = 0; i < N; i++)
        {
            if (below) { if (Y[i] > mid) { zc.Add(X[i]); below = false; } }
            else if (Y[i] < mid) below = true;
        }
        if (zc.Count > 2)
        {
            var d = new List<double>();
            for (int i = 2; i < zc.Count; i++) d.Add(zc[i] - zc[i - 1]);
            return d.Average();
        }
        if (zc.Count > 1) return zc[1] - zc[0];
        return 0;
    }
}
