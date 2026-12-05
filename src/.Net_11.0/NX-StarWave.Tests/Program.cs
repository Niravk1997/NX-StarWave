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

// ---------- Spectrum scaling (same math as every FFT window) ----------
double[] Spectrum(double[] signal, double[] window, out double gain)
{
    int n = signal.Length;
    gain = window.Length / window.Sum();
    var mag = new double[n / 2];
    for (int k = 0; k < n / 2; k++)
    {
        Complex s = 0;
        for (int i = 0; i < n; i++) s += signal[i] * window[i] * Complex.Exp(new Complex(0, -2 * Math.PI * k * i / n));
        mag[k] = Spectrum_Scaling.Bin_Rms(k, n, gain, s.Magnitude);
    }
    return mag;
}
{
    int n = 1024; double fs = 1024;
    var rect = Enumerable.Repeat(1.0, n).ToArray();
    var hann = Enumerable.Range(0, n).Select(i => 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n)).ToArray();
    // 0.5 V DC + 1 Vrms sine at bin 64
    var sig = Enumerable.Range(0, n).Select(i => 0.5 + Math.Sqrt(2) * Math.Sin(2 * Math.PI * 64 * i / fs)).ToArray();

    var m = Spectrum(sig, rect, out _);
    Check("DC bin reads 0.5 V (was 0.707 V before fix)", Near(m[0], 0.5, 1e-9), $"{m[0]:F6}");
    Check("1 Vrms tone reads 1 Vrms / 0 dBV", Near(m[64], 1.0, 1e-9) && Near(Spectrum_Scaling.To_dB(m[64]), 0, 1e-7), $"{m[64]:F6}");

    var mh = Spectrum(sig, hann, out _);
    Check("Hann window: tone amplitude corrected", Near(mh[64], 1.0, 1e-9), $"{mh[64]:F6}");

    Check("silence gives a finite dB value", double.IsFinite(Spectrum_Scaling.To_dB(0)), $"{Spectrum_Scaling.To_dB(0)} dB");
}

// ---------- Power averaging vs dB averaging ----------
{
    var rng = new Random(1);
    int bins = 4000, frames = 64;
    var sumDb = new double[bins]; var sumPow = new double[bins];
    for (int f = 0; f < frames; f++)
        for (int b = 0; b < bins; b++)
        {
            // Rayleigh-distributed magnitude with 1 Vrms mean power (white-noise FFT bin)
            double re = Gaussian(rng) / Math.Sqrt(2), im = Gaussian(rng) / Math.Sqrt(2);
            double db = Spectrum_Scaling.To_dB(Math.Sqrt(re * re + im * im));
            sumDb[b] += db;
            var one = new[] { db }; Spectrum_Scaling.To_Power(one, 1, true); sumPow[b] += one[0];
        }
    double oldAvg = sumDb.Average() / frames;
    var avgPow = sumPow.Select(p => p / frames).ToArray(); Spectrum_Scaling.From_Power(avgPow, bins, true);
    double newAvg = avgPow.Average();
    Check("power averaging reads true noise level (0 dB)", Near(newAvg, 0, 0.1), $"new {newAvg:F2} dB vs old dB-averaging {oldAvg:F2} dB");
}

var rt = new[] { 1.234, 0.001 }; Spectrum_Scaling.To_Power(rt, 2, false); Spectrum_Scaling.From_Power(rt, 2, false);
Check("linear power round trip", Near(rt[0], 1.234, 1e-12) && Near(rt[1], 0.001, 1e-15));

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

// ---------- Fast_Spectrum (real FFT, reused buffers) matches the original complex-FFT path ----------
foreach (int n in new[] { 1000, 1001, 4096, 130000, 7919 })
{
    var rng = new Random(n);
    var x = Enumerable.Range(0, n).Select(i => Math.Sin(2 * Math.PI * 37.3 * i / n) + 0.3 * rng.NextDouble()).ToArray();
    foreach (bool windowed in new[] { false, true })
    {
        double[] w = windowed ? MathNet.Numerics.Window.Hann(n) : null;
        double gain = windowed ? n / w.Sum() : 1;
        var expected = new double[n / 2];
        var c = x.Select((v, i) => new Complex(windowed ? v * w[i] : v, 0)).ToArray();
        Fourier.Forward(c, FourierOptions.NoScaling);
        for (int k = 0; k < n / 2; k++) expected[k] = Spectrum_Scaling.Bin_Rms(k, n, gain, c[k].Magnitude);
        var got = new double[n / 2];
        new Fast_Spectrum().Compute(x, w, gain, got);
        double err = expected.Zip(got, (a, b) => Math.Abs(a - b)).Max();
        Check($"Fast_Spectrum matches complex FFT (N={n}, {(windowed ? "Hann" : "rect")})", err < 1e-9, $"max error {err:E1}");
    }
}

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

static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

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
        Console.WriteLine("FFT of one record (ms), MathNet complex FFT vs new Fast_Spectrum (real input):");
        foreach (int len in new[] { 5000, 15000, 50000, 130000, 500000, 1_000_000 })
        {
            var x = Enumerable.Range(0, len).Select(i => Math.Sin(i * 0.01)).ToArray();
            var c = new Complex[len]; var outp = new double[len / 2]; var fs = new Fast_Spectrum();
            fs.Compute(x, null, 1, outp); for (int i = 0; i < len; i++) c[i] = x[i]; Fourier.Forward(c, FourierOptions.NoScaling);
            var t = Stopwatch.StartNew(); for (int r = 0; r < 3; r++) { for (int i = 0; i < len; i++) c[i] = x[i]; Fourier.Forward(c, FourierOptions.NoScaling); } double mn = t.Elapsed.TotalMilliseconds / 3;
            t.Restart(); for (int r = 0; r < 3; r++) fs.Compute(x, null, 1, outp); double nw = t.Elapsed.TotalMilliseconds / 3;
            Console.WriteLine($"  N={len,9:N0}  MathNet {mn,7:F1}   new {nw,6:F1}   ({mn / nw:F0}x)");
        }

        int n = 1_000_000, frames = 10, half = n / 2;
        var rng = new Random(1);
        var waves = Enumerable.Range(0, 3).Select(f => Make_Waveform(n, f, rng)).ToArray();
        var hann = MathNet.Numerics.Window.Hann(n); double gain = n / hann.Sum();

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
            for (int i = 0; i < half; i++) mag[i] = Spectrum_Scaling.To_dB(Spectrum_Scaling.Bin_Rms(i, n, g, c[i].Magnitude));
            for (int i = 0; i < half; i++) { int v = (int)((mag[i] + 160) / 170 * 100); if (v >= 0 && v < 100) oldMap[v, i] = (oldMap[v, i] ?? 0) + 1; }
            for (int i = 0; i < half; i++) for (int j = 0; j < 100; j++) oldMap[j, i] = oldMap[j, i] * 0.72; // decay pass
        }
        double oldMs = sw.Elapsed.TotalMilliseconds / frames;

        // ---- new path ----
        var fast = new Fast_Spectrum(); var rms = new double[half];
        var p = new Persistence_Spectrum(); p.Configure(1000, 400, 0, 0.5, -160, 10);
        var intensity = new double?[400, 1000];
        sw.Restart();
        for (int f = 0; f < frames; f++)
        {
            fast.Compute(waves[f % 3], hann, gain, rms);
            for (int i = 0; i < half; i++) rms[i] = Spectrum_Scaling.To_dB(rms[i]);
            p.Add_Spectrum(rms, 0, 1.0 / n);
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
        var fast = new Fast_Spectrum(); var rms = new double[n / 2];
        var hann = MathNet.Numerics.Window.BlackmanHarris(n); double gain = n / hann.Sum();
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
            fast.Compute(y, hann, gain, rms);
            for (int i = 0; i < rms.Length; i++) rms[i] = Spectrum_Scaling.To_dB(rms[i]);
            p.Add_Spectrum(rms, 0, 1.0 / n);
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
