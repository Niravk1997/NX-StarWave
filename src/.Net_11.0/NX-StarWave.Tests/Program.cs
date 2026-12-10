using System.Globalization;
using System.Numerics;
using NX_StarWave.Signal_Processing;
using Oscilloscope_Waveform_Data_Process;
using System.Diagnostics;
using MathNet.Numerics.IntegralTransforms;

if (args.Length > 0 && args[0] == "--bench") { Extra.Benchmark(); return 0; }
if (args.Length > 1 && args[0] == "--sinc-demo") { Extra.Sinc_Demo(args[1]); return 0; }
if (args.Length > 1 && args[0] == "--preview") { Extra.Preview(args[1]); return 0; }

int failures = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? "  (" + detail + ")" : "")}");
    if (!ok) failures++;
}

// Full 500M-point size on its own (needs ~5 GB in one block, so it runs in a fresh process)
if (args.Contains("--huge")) { DSP_Tests.Huge(Check); return failures == 0 ? 0 : 1; }
bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

// ---------- Tektronix WFMPre / CURVE parsing ----------
string Wfmpre(int bytNr, string fmt, string order, int n) =>
    $":WFMPRE:BYT_NR {bytNr};BIT_NR {bytNr * 8};ENCDG BIN;BN_FMT {fmt};BYT_OR {order};CH1:WFID \"Ch1, DC coupling, 100mV/div, 500us/div, {n} points, Sample mode\";" +
    $"NR_PT {n};PT_FMT Y;XUNIT \"s\";XINCR 1.0E-5;XZERO 0.0E0;PT_OFF 250;YUNIT \"V\";YMULT 2.0E-3;YOFF {(fmt == "RP" ? (bytNr == 1 ? "1.28E2" : "3.2768E4") : "0.0E0")};YZERO 0.0E0";

List<byte> Curve(int bytNr, int n, Func<int, int> raw, bool lsb)
{
    int len = n * bytNr;
    var b = new List<byte>(System.Text.Encoding.ASCII.GetBytes($":CURVE #{len.ToString().Length}{len}"));
    for (int i = 0; i < n; i++)
    {
        int v = raw(i);
        if (bytNr == 1) b.Add((byte)v);
        else if (lsb) { b.Add((byte)v); b.Add((byte)(v >> 8)); }
        else { b.Add((byte)(v >> 8)); b.Add((byte)v); }
    }
    b.Add((byte)'\n');
    return b;
}

var parser = new Tektronix_TDS_Waveform_Data_Process();
const int N = 500;

foreach (var culture in new[] { "en-CA", "fr-CA", "de-DE" })
{
    CultureInfo.CurrentCulture = new CultureInfo(culture);
    try
    {
        var (x, y, total, start, stop, pts, info) = parser.Process_Waveform_Data(Wfmpre(2, "RP", "MSB", N), Curve(2, N, i => 32768 + 1000, false));
        Check($"parse succeeds under {culture} locale", pts == N && Near(y[0], 2.0, 1e-12), $"y[0]={y[0]}");
    }
    catch (Exception e) { Check($"parse succeeds under {culture} locale", false, e.Message); }
}
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

{
    var (x, y, total, start, stop, pts, info) = parser.Process_Waveform_Data(Wfmpre(2, "RP", "MSB", N), Curve(2, N, i => 32768 + i, false));
    double maxStepErr = 0;
    for (int i = 1; i < N; i++) maxStepErr = Math.Max(maxStepErr, Math.Abs((x[i] - x[i - 1]) - 1e-5));
    Check("time axis spacing equals XINCR exactly", maxStepErr < 1e-15, $"max error {maxStepErr:E2} s");
    Check("time axis starts at -PT_OFF*XINCR", Near(x[0], -250 * 1e-5, 1e-15));
    Check("16-bit unsigned MSB values", Near(y[10], 10 * 2e-3, 1e-12), $"y[10]={y[10]}");
    Check("channel info", info == "CH1,\"s\",\"V\"", info);
}
{
    var (_, y, _, _, _, _, _) = parser.Process_Waveform_Data(Wfmpre(2, "RI", "MSB", N), Curve(2, N, i => -1000, false));
    Check("16-bit signed (RI) negative values", Near(y[0], -2.0, 1e-12), $"y[0]={y[0]}");
}
{
    var (_, y, _, _, _, _, _) = parser.Process_Waveform_Data(Wfmpre(2, "RP", "LSB", N), Curve(2, N, i => 32768 + 300, true));
    Check("16-bit LSB-first byte order", Near(y[0], 0.6, 1e-12), $"y[0]={y[0]}");
}
{
    var (_, y, _, _, _, _, _) = parser.Process_Waveform_Data(Wfmpre(1, "RP", "MSB", N), Curve(1, N, i => 128 + 50, false));
    Check("8-bit unsigned values", Near(y[0], 0.1, 1e-12), $"y[0]={y[0]}");
}
{
    var (_, y, _, _, _, _, _) = parser.Process_Waveform_Data(Wfmpre(1, "RI", "MSB", N), Curve(1, N, i => -50, false));
    Check("8-bit signed (RI) values", Near(y[0], -0.1, 1e-12), $"y[0]={y[0]}");
}
{
    var curve = Curve(2, N, i => 32768, false); curve.RemoveRange(100, 200);
    try { parser.Process_Waveform_Data(Wfmpre(2, "RP", "MSB", N), curve); Check("truncated CURVE is reported", false); }
    catch (FormatException e) { Check("truncated CURVE is reported", e.Message.Contains("Incomplete"), e.Message); }
}
{
    int expected = parser.Curve_Expected_Bytes_Quick(Wfmpre(2, "RP", "MSB", N));
    Check("expected byte count matches CURVE length", expected == Curve(2, N, i => 0, false).Count, $"{expected}");
}

// ---------- Mixed_Radix_FFT vs MathNet on many lengths ----------
{
    var sizes = Enumerable.Range(1, 300).Concat(new[] { 500, 1000, 2500, 5000, 15000, 50000, 130000, 1024, 4096, 65536, 7919, 100003, 2 * 7919, 3 * 67, 1_000_000 }).ToList();
    double worst = 0; int worstN = 0;
    foreach (int n in sizes)
    {
        var rng = new Random(n);
        var a = Enumerable.Range(0, n).Select(_ => new Complex(rng.NextDouble() - 0.5, rng.NextDouble() - 0.5)).ToArray();
        var b = (Complex[])a.Clone();
        Fourier.Forward(a, FourierOptions.NoScaling);
        new Mixed_Radix_FFT(n).Forward(b);
        double scale = Math.Max(1e-12, a.Max(v => v.Magnitude));
        double err = a.Zip(b, (u, v) => (u - v).Magnitude).Max() / scale;
        if (err > worst) { worst = err; worstN = n; }
    }
    // MathNet's own error reaches ~4e-10 at 1M points (Bluestein), so agreement is checked at 1e-9 ...
    Check($"Mixed_Radix_FFT matches MathNet on {sizes.Count} lengths (1..300, scope lengths, primes, 1M)", worst < 1e-9, $"worst relative difference {worst:E1} at N={worstN}");

    // ... and accuracy against an exactly computed DFT (integer angle reduction + compensated sums)
    foreach (int n in new[] { 130000, 100003, 1_000_000 })
    {
        var rng = new Random(n);
        var x = Enumerable.Range(0, n).Select(_ => new Complex(rng.NextDouble() - 0.5, rng.NextDouble() - 0.5)).ToArray();
        var b = (Complex[])x.Clone(); new Mixed_Radix_FFT(n).Forward(b);
        double scale = b.Max(v => v.Magnitude), err = 0;
        foreach (int f in new[] { 1, 7, n / 3, n / 2, n - 1 })
        {
            double sr = 0, si = 0, cr = 0, ci = 0;
            for (int t = 0; t < n; t++)
            {
                double ang = -2 * Math.PI * ((long)t * f % n) / n, c = Math.Cos(ang), sn = Math.Sin(ang);
                double yr = x[t].Real * c - x[t].Imaginary * sn - cr; double tr = sr + yr; cr = (tr - sr) - yr; sr = tr;
                double yi = x[t].Real * sn + x[t].Imaginary * c - ci; double ti = si + yi; ci = (ti - si) - yi; si = ti;
            }
            err = Math.Max(err, (b[f] - new Complex(sr, si)).Magnitude / scale);
        }
        Check($"Mixed_Radix_FFT vs exact DFT (N={n:N0})", err < 1e-13, $"relative error {err:E1}");
    }
}

// ---------- shared spectrum library (every FFT window) ----------
DSP_Tests.Run((n, ok, d) => Check(n, ok, d));

// ---------- waveform windows (statistics, averaging, gated measurements) ----------
Waveform_Tests.Run((n, ok, d) => Check(n, ok, d));

// ---------- Persistence_Spectrum (color graded display) ----------
{
    var p = new Persistence_Spectrum();
    p.Configure(200, 101, 0, 1000, -100, 0);          // 1 row per dB
    var flat = Enumerable.Repeat(-40.0, 1001).ToArray(); // bins every 1 Hz
    p.Add_Spectrum(flat, 0, 1);
    int row = 40;
    bool allOne = Enumerable.Range(0, 200).All(c => p.Hits_At(row, c) == 1f);
    bool othersEmpty = Enumerable.Range(0, 101).Where(r => r != row).All(r => Enumerable.Range(0, 200).All(c => p.Hits_At(r, c) == 0));
    Check("flat -40 dB trace lands on one row, one hit per cell", allOne && othersEmpty);

    p.Clear();
    var spike = (double[])flat.Clone(); spike[500] = -5; // one tall bin
    p.Add_Spectrum(spike, 0, 1);
    int col = 100; // 500 Hz -> column 100
    bool connected = Enumerable.Range(5, 36).All(r => p.Hits_At(r, col) >= 1f || p.Hits_At(r, col - 1) >= 1f);
    Check("one-bin spike is drawn as a continuous vertical line (no gaps)", connected);

    p.Clear();
    var sparse = new double[] { -90, -10, -90, -10, -90, -10, -90, -10, -90, -10, -90 }; // 11 bins over 200 columns
    p.Add_Spectrum(sparse, 0, 100);
    int gaps = Enumerable.Range(0, 200).Count(c => Enumerable.Range(0, 101).All(r => p.Hits_At(r, c) == 0));
    Check("sparse spectrum (fewer bins than columns) leaves no empty columns", gaps == 0, $"{gaps} gaps");

    p.Clear();
    for (int i = 0; i < 10; i++) p.Add_Spectrum(flat, 0, 1);
    p.Decay(elapsed_Seconds: 1.0, persistence_Seconds: 1.0);
    Check("variable persistence decays by e^-1 per time constant", Math.Abs(p.Hits_At(row, 0) - 10 / Math.E) < 1e-4, $"{p.Hits_At(row, 0):F4}");

    var intensity = new double?[101, 200];
    p.Add_Spectrum(Enumerable.Repeat(-70.0, 1001).ToArray(), 0, 1); // rare trace: 1 hit vs ~3.68
    p.Fill_Intensity(intensity, log_Scale: true);
    Check("intensity: empty cells are null, busiest cell is 1, rare trace visible", intensity[0, 0] == null && Math.Abs(intensity[row, 0].Value - 1) < 1e-9 && intensity[70, 0] > 0.3, $"rare={intensity[70, 0]:F2}");

    {
        // Pixel path (used by the app) agrees with the intensity mapping: identity palette -> index ~ intensity*255
        var identity = Enumerable.Range(0, 256).Select(i => unchecked((int)0xFF000000) | i).ToArray();
        foreach (bool log in new[] { true, false })
        {
            var px = new int[101 * 200]; var inten = new double?[101, 200];
            p.Fill_Pixels(px, identity, log); p.Fill_Intensity(inten, log);
            int maxDiff = 0; bool nullsAgree = true;
            for (int r = 0; r < 101; r++) for (int c = 0; c < 200; c++)
            {
                var v = inten[r, c]; int pix = px[r * 200 + c];
                if (v == null) { nullsAgree &= pix == 0; continue; }
                nullsAgree &= pix != 0;
                maxDiff = Math.Max(maxDiff, Math.Abs((pix & 0xFF) - (int)Math.Min(255, Math.Floor(v.Value * 256))));
            }
            Check($"pixel output matches intensity mapping ({(log ? "log" : "linear")})", nullsAgree && maxDiff <= 1, $"max palette index difference {maxDiff}");
        }
    }

    p.Clear();
    p.Add_Spectrum(Enumerable.Repeat(50.0, 1001).ToArray(), 0, 1);
    Check("out-of-range values are pinned to the screen edge", p.Hits_At(0, 10) == 1f);
}

// ---------- Sinc_Resampler (oscilloscope sin(x)/x interpolation) ----------
{
    double Truth(double t, double f) => Math.Sin(2 * Math.PI * f * t + 0.4);
    foreach (var (f, tol) in new[] { (0.1, 1e-4), (0.3, 1e-4), (0.4, 1e-2) }) // ~80 dB filter design; 0.4 is near Nyquist
    {
        int n = 400, L = 8;
        var y = Enumerable.Range(0, n).Select(i => Truth(i, f)).ToArray();
        var o = new double[n * L];
        Sinc_Resampler.Resample(y, L, o);
        bool exact = Enumerable.Range(0, n).All(i => o[i * L] == y[i]);
        double err = 0;
        for (int k = 40 * L; k < (n - 40) * L; k++) err = Math.Max(err, Math.Abs(o[k] - Truth((double)k / L, f)));
        Check($"sinc x{L}: passes through every sample, matches a {f} cycles/sample sine between them", exact && err < tol, $"max error {err:E1}");
    }
    {
        var dc = Enumerable.Repeat(1.25, 100).ToArray(); var o = new double[100 * 5];
        Sinc_Resampler.Resample(dc, 5, o);
        Check("sinc keeps a constant level exactly (no ripple)", o.All(v => Math.Abs(v - 1.25) < 1e-12));
    }
    {
        var y = Enumerable.Range(0, 64).Select(i => Truth(i, 0.2)).ToArray(); var o = new double[64 * 10];
        Sinc_Resampler.Resample(y, 10, o);
        Check("no edge ringing: output stays within the signal's range at the record ends", o.Max() < 1.05 && o.Min() > -1.05, $"range {o.Min():F3}..{o.Max():F3}");
    }
    {
        int n = 130000, L = 10; var y = Enumerable.Range(0, n).Select(i => Truth(i, 0.07)).ToArray(); var o = new double[n * L];
        Sinc_Resampler.Resample(y, L, o);
        var sw = System.Diagnostics.Stopwatch.StartNew(); Sinc_Resampler.Resample(y, L, o);
        Check($"130k points x{L} sinc in reasonable time", sw.ElapsedMilliseconds < 2000, $"{sw.ElapsedMilliseconds} ms (old O(N^2) version: ~1.7e11 sinc evaluations)");
    }
}

// ---------- scope display ----------
Scope_Display_Tests.Run((n, ok, d) => Check(n, ok, d));

// ---------- automatic measurements ----------
{
    int at = Array.IndexOf(args, "--sqlite");
    Measurement_Tests.Run((n, ok, d) => Check(n, ok, d), at >= 0 && at + 1 < args.Length ? args[at + 1] : null);
}

Console.WriteLine(failures == 0 ? "\nAll checks passed." : $"\n{failures} check(s) failed.");
return failures == 0 ? 0 : 1;

static class Extra
{
    // Scope-like case: a 0.27 cycles/sample tone, only ~3.7 samples per period, 40-point record, x10 interpolation
    public static void Sinc_Demo(string path)
    {
        int n = 40, L = 10; double dt = 1e-6, f = 0.27, start = 0, stop = start + n * dt; // Stop_Time as the parser reports it
        double Truth(double t) => Math.Sin(2 * Math.PI * f * t / dt + 0.4);
        var t0 = Enumerable.Range(0, n).Select(i => start + i * dt).ToArray();
        var y = t0.Select(Truth).ToArray();
        var (ox, oy) = Sinc_Old.Run(y, L, start, stop, n);
        var ny = new double[n * L]; Sinc_Resampler.Resample(y, L, ny);
        using var w = new StreamWriter(path);
        w.WriteLine("kind,t,y");
        for (int i = 0; i < n; i++) w.WriteLine($"sample,{t0[i]:R},{y[i]:R}");
        for (int k = 0; k < n * L; k++) w.WriteLine($"old,{ox[k]:R},{oy[k]:R}");
        for (int k = 0; k < n * L; k++) w.WriteLine($"new,{start + k * dt / L:R},{ny[k]:R}");
        for (int k = 0; k < n * L * 4; k++) { double t = start + k * dt / (L * 4); w.WriteLine($"true,{t:R},{Truth(t):R}"); }
    }

    // Simulated scope acquisition: carrier + intermittent hopping tone + noise, 1M points
    public static double[] Make_Waveform(int n, int frame, Random rng)
    {
        double fs = 1.0; var y = new double[n];
        double hop = 0.08 + 0.02 * (frame % 7);
        bool burst = frame % 9 == 0;
        for (int i = 0; i < n; i++)
            y[i] = 1.0 * Math.Sin(2 * Math.PI * 0.05 * i / fs) + (frame % 3 == 0 ? 0.05 * Math.Sin(2 * Math.PI * hop * i) : 0)
                 + (burst ? 0.02 * Math.Sin(2 * Math.PI * 0.31 * i) : 0) + 0.001 * (rng.NextDouble() - 0.5);
        return y;
    }

    public static void Benchmark()
    {
        Console.WriteLine("Spectrum of one record (ms): MathNet complex FFT + per-frame arrays (old windows) vs Spectrum_Processor (Hann, dB):");
        foreach (int len in new[] { 5000, 15000, 50000, 130000, 500000, 1_000_000, 4_000_000 })
        {
            var x = Enumerable.Range(0, len).Select(i => Math.Sin(i * 0.01)).ToArray();
            var sp = new Spectrum_Processor(); var set = Spectrum_Settings.Default with { Window = Spectrum_Window.Hann };
            sp.Process(x, 1e-9, 0, set); sp.Process(x, 1e-9, 0, set); // both result buffers allocated
            int reps = len > 1_000_000 ? 2 : 5;
            // new path first, so the old path's worker-thread garbage is not counted against it
            long a0 = GC.GetTotalAllocatedBytes(true);
            var t = Stopwatch.StartNew(); for (int r = 0; r < reps; r++) sp.Process(x, 1e-9, 0, set); double new_ms = t.Elapsed.TotalMilliseconds / reps;
            double new_mb = (GC.GetTotalAllocatedBytes(true) - a0) / 1e6 / reps;
            a0 = GC.GetTotalAllocatedBytes(true);
            t.Restart();
            for (int r = 0; r < reps; r++)
            {
                var w = MathNet.Numerics.Window.Hann(len); double g = len / w.Sum();
                var c = new Complex[len]; for (int i = 0; i < len; i++) c[i] = new Complex(x[i] * w[i], 0);
                Fourier.Forward(c, FourierOptions.NoScaling);
                var mag = new double[len / 2]; var fr = new double[len / 2];
                for (int i = 0; i < len / 2; i++) { double a = c[i].Magnitude * g / len * (i == 0 ? 1 : Math.Sqrt(2)); mag[i] = 20 * Math.Log10(Math.Max(a, 1e-20)); fr[i] = i; }
            }
            double old_ms = t.Elapsed.TotalMilliseconds / reps; double old_mb = (GC.GetTotalAllocatedBytes(true) - a0) / 1e6 / reps;
            Console.WriteLine($"  N={len,9:N0}  old {old_ms,7:F1} ms {old_mb,6:F0} MB/frame   new {new_ms,6:F1} ms {new_mb,5:F1} MB/frame   ({old_ms / new_ms:F1}x)");
        }

        Console.WriteLine("Averaging 100 spectra of a 1M-point record: old N x K arrays vs progressive average:");
        {
            int bins = 500_000, K = 100;
            long m0 = GC.GetTotalMemory(true);
            var keep = new double[K, bins]; var keepf = new double[K, bins];
            long old_bytes = GC.GetTotalMemory(true) - m0;
            var spec = new double[bins]; for (int i = 0; i < bins; i++) spec[i] = i % 7;
            var t = Stopwatch.StartNew();
            for (int f = 0; f < 5; f++) { var sum = new double[bins]; for (int k = 0; k < K; k++) for (int i = 0; i < bins; i++) sum[i] += keep[k, i]; }
            double old_ms = t.Elapsed.TotalMilliseconds / 5;
            GC.KeepAlive(keep); GC.KeepAlive(keepf);
            var avg = new Spectrum_Averager();
            t.Restart(); for (int f = 0; f < 5; f++) avg.Apply(spec, Spectrum_Average_Mode.Power_Average, K); double new_ms = t.Elapsed.TotalMilliseconds / 5;
            Console.WriteLine($"  old {old_bytes / 1e6:F0} MB, {old_ms:F0} ms/frame   new {bins * 8 / 1e6:F0} MB, {new_ms:F1} ms/frame");
        }

        int n = 1_000_000, frames = 10, half = n / 2;
        var rng = new Random(1);
        var waves = Enumerable.Range(0, 3).Select(f => Make_Waveform(n, f, rng)).ToArray();
        var hann = MathNet.Numerics.Window.Hann(n);

        // ---- old path: complex FFT + per-frame allocations + window regenerated + double?[100, N/2] hit map ----
        long memBefore = GC.GetTotalMemory(true);
        var oldMap = new double?[100, half];
        long oldMapBytes = GC.GetTotalMemory(true) - memBefore;
        var sw = Stopwatch.StartNew();
        for (int f = 0; f < frames; f++)
        {
            var w = MathNet.Numerics.Window.Hann(n); double g = n / w.Sum();
            var y = (double[])waves[f % 3].Clone(); for (int i = 0; i < n; i++) y[i] *= w[i];
            var c = new Complex[n]; for (int i = 0; i < n; i++) c[i] = new Complex(y[i], 0);
            Fourier.Forward(c, FourierOptions.NoScaling);
            var mag = new double[half];
            for (int i = 0; i < half; i++) mag[i] = Spectrum_Scaling.To_dB(c[i].Magnitude * g / n * (i == 0 ? 1 : Math.Sqrt(2)));
            for (int i = 0; i < half; i++) { int v = (int)((mag[i] + 160) / 170 * 100); if (v >= 0 && v < 100) oldMap[v, i] = (oldMap[v, i] ?? 0) + 1; }
            for (int i = 0; i < half; i++) for (int j = 0; j < 100; j++) oldMap[j, i] = oldMap[j, i] * 0.72; // decay pass
        }
        double oldMs = sw.Elapsed.TotalMilliseconds / frames;

        // ---- new path ----
        var proc = new Spectrum_Processor(); var hann_set = Spectrum_Settings.Default with { Window = Spectrum_Window.Hann };
        var p = new Persistence_Spectrum(); p.Configure(1000, 400, 0, 0.5, -160, 10);
        var intensity = new double?[400, 1000];
        sw.Restart();
        for (int f = 0; f < frames; f++)
        {
            var r = proc.Process(waves[f % 3], 1.0, 0, hann_set);
            p.Add_Spectrum(r.Magnitude, 0, 1.0 / n);
            p.Decay(0.03, 1.0);
        }
        double newMs = sw.Elapsed.TotalMilliseconds / frames;
        var px = new int[1000 * 400]; var pal = Enumerable.Range(0, 256).ToArray();
        p.Fill_Pixels(px, pal, true);
        sw.Restart(); for (int k = 0; k < 10; k++) p.Fill_Pixels(px, pal, true); double fillMs = sw.Elapsed.TotalMilliseconds / 10;

        Console.WriteLine($"1M-point waveform, Hann window, per frame (excluding drawing):");
        Console.WriteLine($"  old: {oldMs,7:F1} ms   hit map {oldMapBytes / 1e6:F0} MB, heatmap bitmap {half:N0} x 100 px");
        Console.WriteLine($"  new: {newMs,7:F1} ms   hit map {1000 * 400 * 4 / 1e6:F1} MB, heatmap bitmap 1,000 x 400 px (+{fillMs:F1} ms to color the grid once per redraw, off the UI thread)");
        Console.WriteLine($"  speed-up: {oldMs / newMs:F1}x");
    }

    // Writes the color graded display as a PPM image using the same palette the app uses
    public static void Preview(string path)
    {
        int n = 20000; var rng = new Random(2);
        var proc = new Spectrum_Processor(); var bh = Spectrum_Settings.Default with { Window = Spectrum_Window.Blackman_Harris };
        var p = new Persistence_Spectrum(); p.Configure(900, 360, 0, 0.5, -180, 10);
        for (int f = 0; f < 400; f++)
        {
            var y = new double[n];
            double hop = 0.18 + 0.12 * rng.NextDouble();            // frequency-hopping signal
            double drift = 0.35 + 0.01 * Math.Sin(f / 15.0);        // slowly drifting tone
            bool rare = f % 37 == 0;                                // rare glitch
            for (int i = 0; i < n; i++)
                y[i] = Math.Sin(2 * Math.PI * 0.05 * i) + 0.3 * Math.Sin(2 * Math.PI * 0.10 * i)
                     + 0.01 * Math.Sin(2 * Math.PI * hop * i) + 0.003 * Math.Sin(2 * Math.PI * drift * i)
                     + (rare ? 0.05 * Math.Sin(2 * Math.PI * 0.44 * i) : 0) + 2e-5 * (rng.NextDouble() + rng.NextDouble() - 1) * 3;
            p.Add_Spectrum(proc.Process(y, 1.0, 0, bh).Magnitude, 0, 1.0 / n);
        }
        var pal = Enumerable.Range(0, 256).Select(i => { var (R, G, B) = Persistence_Palette.Color_At((byte)i); return unchecked((int)0xFF000000) | (R << 16) | (G << 8) | B; }).ToArray();
        var px = new int[360 * 900]; p.Fill_Pixels(px, pal, true);
        using var fs = File.Create(path);
        var hdr = System.Text.Encoding.ASCII.GetBytes($"P6 900 360 255\n"); fs.Write(hdr);
        for (int r = 0; r < 360; r++) for (int c = 0; c < 900; c++)
        {
            int v = px[r * 900 + c];
            fs.WriteByte((byte)(v >> 16)); fs.WriteByte((byte)(v >> 8)); fs.WriteByte((byte)v); // transparent -> black screen
        }
    }
}

static class Sinc_Old
{
    // The original implementation, verbatim apart from names, for comparison
    static double Sinc(double x) { if (x == 0.0) return 1.0; x *= Math.PI; return Math.Sin(x) / x; }
    static double[] Linspace(double a, double b, int n) { double s = (b - a) / (n - 1.0); var r = new double[n]; for (int i = 0; i < n; i++) r[i] = a + s * i; return r; }
    public static (double[], double[]) Run(double[] Y, int L, double Start_Time, double Stop_Time, int N)
    {
        int M = N * L; var New_X = Linspace(Start_Time, Stop_Time, M); var New_Y = new double[M];
        var U = Linspace(1, N, M); var Xa = Linspace(1, N, N);
        for (int i = 0; i < M; i++) { double s = 0; for (int j = 0; j < N; j++) s += Y[j] * Sinc(U[i] - Xa[j]); New_Y[i] = s; }
        return (New_X, New_Y);
    }
}
