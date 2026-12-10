using System.Numerics;
using MathNet.Numerics.IntegralTransforms;
using NX_StarWave.Signal_Processing;

/// <summary>Checks of the shared NX_StarWave.DSP spectrum code used by every FFT window.</summary>
static class DSP_Tests
{
    static bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

    static double[] Tone(int n, double cycles, double rms, double phase_rad = 0, double dc = 0)
    {
        var y = new double[n];
        double a = rms * Math.Sqrt(2);
        for (int i = 0; i < n; i++) y[i] = dc + a * Math.Cos(2 * Math.PI * cycles * i / n + phase_rad);
        return y;
    }

    static Spectrum_Settings Linear(Spectrum_Window w) => Spectrum_Settings.Default with { Window = w, Units = Spectrum_Units.Linear_rms };

    public static void Run(Checker Check)
    {
        // ---------- Real_FFT vs MathNet complex FFT ----------
        {
            var sizes = Enumerable.Range(2, 199).Concat(new[] { 1000, 1001, 4096, 7919, 15000, 130000, 100003, 1 << 20 }).ToList();
            double worst = 0; int worst_n = 0;
            foreach (int n in sizes)
            {
                var rng = new Random(n);
                var x = Enumerable.Range(0, n).Select(_ => rng.NextDouble() - 0.5).ToArray();
                var c = x.Select(v => new Complex(v, 0)).ToArray();
                Fourier.Forward(c, FourierOptions.NoScaling);
                var fft = new Real_FFT(n);
                var got = new Complex[fft.Bins];
                fft.Forward(x, got);
                double scale = Math.Max(1e-12, c.Max(v => v.Magnitude)), err = 0;
                for (int k = 0; k < fft.Bins; k++) err = Math.Max(err, (got[k] - c[k]).Magnitude / scale);
                if (err > worst) { worst = err; worst_n = n; }
            }
            Check($"Real_FFT matches MathNet complex FFT on {sizes.Count} even and odd lengths", worst < 1e-9, $"worst relative difference {worst:E1} at N={worst_n}");

            // zero padding is implicit: a short input equals the explicitly padded one
            var fft2 = new Real_FFT(1024);
            var shortx = Enumerable.Range(0, 1000).Select(i => Math.Sin(i * 0.3)).ToArray();
            var padded = shortx.Concat(new double[24]).ToArray();
            var a = new Complex[512]; var b = new Complex[512];
            fft2.Forward(shortx, a); fft2.Forward(padded, b);
            Check("Real_FFT zero-pads a shorter input", a.Zip(b, (u, v) => (u - v).Magnitude).Max() < 1e-12);
        }

        // ---------- windows ----------
        {
            var mathnet = new Dictionary<Spectrum_Window, Func<int, double[]>>
            {
                [Spectrum_Window.Hamming] = MathNet.Numerics.Window.Hamming,
                [Spectrum_Window.Hamming_Periodic] = MathNet.Numerics.Window.HammingPeriodic,
                [Spectrum_Window.Hann] = MathNet.Numerics.Window.Hann,
                [Spectrum_Window.Hann_Periodic] = MathNet.Numerics.Window.HannPeriodic,
                [Spectrum_Window.Blackman_Harris] = MathNet.Numerics.Window.BlackmanHarris,
                [Spectrum_Window.Blackman_Nuttall] = MathNet.Numerics.Window.BlackmanNuttall,
                [Spectrum_Window.Lanczos] = MathNet.Numerics.Window.Lanczos,
                [Spectrum_Window.Lanczos_Periodic] = MathNet.Numerics.Window.LanczosPeriodic,
                [Spectrum_Window.Cosine] = MathNet.Numerics.Window.Cosine,
                [Spectrum_Window.Cosine_Periodic] = MathNet.Numerics.Window.CosinePeriodic,
                [Spectrum_Window.Triangular] = MathNet.Numerics.Window.Triangular,
            };
            double worst = 0; string worst_w = "";
            foreach (int len in new[] { 2, 7, 8, 1000, 1001, 65537, 1 << 20 })
                foreach (var kv in mathnet)
                {
                    var mine = Window_Functions.Create(kv.Key, len).Values;
                    var theirs = kv.Value(len);
                    double e = mine.Zip(theirs, (u, v) => Math.Abs(u - v)).Max();
                    if (e > worst) { worst = e; worst_w = $"{Window_Functions.Name(kv.Key)} N={len}"; }
                }
            Check("all 11 windows match MathNet's (computed on the fly, no window arrays)", worst < 1e-13, $"worst difference {worst:E1} ({worst_w})");
            var shape = Window_Functions.Shape(Spectrum_Window.Blackman_Harris, 500_000_000);
            var tail = new double[1000]; shape.Fill(499_999_000, tail);
            double tail_err = 0;
            for (int i = 0; i < 1000; i++)
            {
                double t = 2 * Math.PI * (499_999_000.0 + i) / 499_999_999.0;
                double exact = 0.35875 - 0.48829 * Math.Cos(t) + 0.14128 * Math.Cos(2 * t) - 0.01168 * Math.Cos(3 * t);
                tail_err = Math.Max(tail_err, Math.Abs(exact - tail[i]));
            }
            Check("500M-point window: end values exact, coherent gain and ENBW", tail_err < 1e-13 && Near(shape.Coherent_Gain, 0.35875, 1e-8) && Near(shape.ENBW_Bins, 2.0044, 1e-3),
                $"error {tail_err:E1}, gain {shape.Coherent_Gain:F9}, ENBW {shape.ENBW_Bins:F4}");
            Check("menu indices map to the same windows as before (0 rect .. 11 triangular, 12 flat top)",
                Window_Functions.From_Index(0) == Spectrum_Window.Rectangular && Window_Functions.From_Index(3) == Spectrum_Window.Hann
                && Window_Functions.From_Index(11) == Spectrum_Window.Triangular && Window_Functions.From_Index(12) == Spectrum_Window.Flat_Top
                && Window_Functions.From_Index(99) == Spectrum_Window.Rectangular);

            double enbw_rect = Window_Functions.Create(Spectrum_Window.Rectangular, 4096).ENBW_Bins;
            double enbw_hann = Window_Functions.Create(Spectrum_Window.Hann_Periodic, 4096).ENBW_Bins;
            double enbw_flat = Window_Functions.Create(Spectrum_Window.Flat_Top, 4096).ENBW_Bins;
            double enbw_bh = Window_Functions.Create(Spectrum_Window.Blackman_Harris, 4096).ENBW_Bins;
            Check("ENBW: rectangular 1.00, Hann 1.50, Blackman-Harris 2.00, flat top 3.77 bins",
                Near(enbw_rect, 1, 1e-12) && Near(enbw_hann, 1.5, 1e-9) && Near(enbw_bh, 2.0, 0.01) && Near(enbw_flat, 3.77, 0.01),
                $"{enbw_rect:F3} {enbw_hann:F3} {enbw_bh:F3} {enbw_flat:F3}");
            Check("window of length 1 falls back to rectangular", Window_Functions.Create(Spectrum_Window.Hann, 1).Values == null);
        }

        // ---------- amplitude: every window reads a 1 Vrms on-bin tone as 1 Vrms, DC as its value ----------
        {
            int n = 4096;
            var y = Tone(n, 256, 1.0, 0.3);
            double worst = 0; string worst_w = "";
            foreach (var w in Window_Functions.All)
            {
                var r = new Spectrum_Processor().Process(y, 1e-6, 0, Linear(w));
                double e = Math.Abs(r.Magnitude[256] - 1.0);
                if (e > worst) { worst = e; worst_w = Window_Functions.Name(w); }
            }
            // (the cosine and triangular windows leak ~1e-6 from the tone's negative-frequency image)
            Check($"1 Vrms tone reads 1 Vrms with all {Window_Functions.All.Count} windows", worst < 1e-5, $"worst error {worst:E1} ({worst_w})");
            var rr = new Spectrum_Processor().Process(Tone(n, 256, 1.0, 0.3, dc: 0.25), 1e-6, 0, Linear(Spectrum_Window.Rectangular));
            Check("DC reads its value (0.25 V)", Near(rr.Magnitude[0], 0.25, 1e-12), $"{rr.Magnitude[0]:F6}");
            var db = new Spectrum_Processor().Process(y, 1e-6, 0, Spectrum_Settings.Default);
            Check("dBV rms: 1 Vrms = 0 dBV, max bin found", Near(db.Magnitude[256], 0, 1e-8) && db.Max_Bin == 256 && Near(db.Max, 0, 1e-8));
            Check("frequency axis: k * fs / N", Near(rr.Frequency[256], 256 * 1e6 / n, 1e-6) && Near(rr.Bin_Width, 1e6 / n, 1e-9));
            var silent = new Spectrum_Processor().Process(new double[512], 1e-6, 0, Spectrum_Settings.Default);
            Check("silence gives finite dB values", silent.Magnitude.All(double.IsFinite) && double.IsFinite(silent.Min));
        }

        // ---------- scalloping: flat top reads a tone half-way between bins correctly ----------
        {
            int n = 4096;
            var y = Tone(n, 256.5, 1.0);
            double Peak(Spectrum_Window w) => new Spectrum_Processor().Process(y, 1e-6, 0, Spectrum_Settings.Default with { Window = w }).Max;
            double flat = Peak(Spectrum_Window.Flat_Top), hann = Peak(Spectrum_Window.Hann_Periodic), rect = Peak(Spectrum_Window.Rectangular);
            Check("half-bin tone: flat top within 0.02 dB (Hann -1.4 dB, rectangular -3.9 dB)", Math.Abs(flat) < 0.02 && Near(hann, -1.42, 0.05) && Near(rect, -3.92, 0.05),
                $"flat {flat:F3} dB, Hann {hann:F2} dB, rect {rect:F2} dB");
        }

        // ---------- noise: Parseval with ENBW ----------
        {
            int n = 1 << 16; var rng = new Random(5);
            var y = new double[n]; for (int i = 0; i < n; i++) y[i] = 0.1 * Gaussian(rng);
            foreach (var w in new[] { Spectrum_Window.Rectangular, Spectrum_Window.Hann_Periodic, Spectrum_Window.Flat_Top })
            {
                var r = new Spectrum_Processor().Process(y, 1e-6, 0, Linear(w));
                double sum = 0; for (int k = 1; k < r.Bins; k++) sum += r.Magnitude[k] * r.Magnitude[k];
                double rms = Math.Sqrt(sum / r.ENBW_Bins);
                Check($"noise power / ENBW gives the signal RMS ({Window_Functions.Name(w)})", Near(rms, 0.1, 0.002), $"{rms:F4} V");
            }
        }

        // ---------- FFT length ----------
        {
            Check("length settings resolve", Spectrum_Length.Resolve(Spectrum_Length.Whole_Record, 1000) == 1000
                && Spectrum_Length.Resolve(Spectrum_Length.Next_Power_Of_Two, 1000) == 1024
                && Spectrum_Length.Resolve(Spectrum_Length.Next_Power_Of_Two, 1024) == 1024
                && Spectrum_Length.Resolve(4096, 1000) == 4096);

            var y = Tone(1000, 100, 1.0);
            var p = new Spectrum_Processor();
            var r = p.Process(y, 1e-6, 0, Spectrum_Settings.Default with { Fft_Length = Spectrum_Length.Next_Power_Of_Two, Window = Spectrum_Window.Flat_Top });
            Check("zero-padded 1000 -> 1024 points: bins, RBW from the 1000 real samples, tone amplitude", r.Fft_Length == 1024 && r.Bins == 512 && r.Samples_Used == 1000 && r.Zero_Padded
                && Near(r.RBW, r.ENBW_Bins * 1e6 / 1000, 1e-6) && Math.Abs(r.Max) < 0.03 && Near(r.Frequency[r.Max_Bin], 100e3, r.Bin_Width),
                $"{r.Fft_Length} pt, peak {r.Max:F3} dB at {r.Frequency[r.Max_Bin]:F0} Hz");

            var y2 = Tone(8192, 1024, 1.0);
            var r2 = new Spectrum_Processor().Process(y2, 1e-6, 0, Linear(Spectrum_Window.Hann_Periodic) with { Fft_Length = 1024 });
            Check("1024-point FFT of an 8192-point record uses the middle 1024 samples", r2.Fft_Length == 1024 && r2.Samples_Used == 1024 && r2.First_Sample == 3584
                && Near(r2.Magnitude[128], 1.0, 1e-9), $"first {r2.First_Sample}, tone {r2.Magnitude[128]:F6}");

            var r3 = new Spectrum_Processor().Process(y, 1e-6, 0, Linear(Spectrum_Window.Rectangular) with { Fft_Length = 1 << 16 });
            Check("long zero padding interpolates the spectrum (64k-point FFT of 1000 samples)", r3.Bins == 32768 && Near(r3.Magnitude.Max(), 1.0, 1e-3));
        }

        // ---------- averaging and max hold ----------
        {
            int n = 4096; var rng = new Random(9);
            var p = new Spectrum_Processor();
            var s = Spectrum_Settings.Default with { Window = Spectrum_Window.Hann_Periodic, Average_Mode = Spectrum_Average_Mode.Power_Average, Average_Count = 64 };
            Spectrum_Result r = null;
            double single_spread = 0;
            for (int f = 0; f < 64; f++)
            {
                var y = new double[n]; for (int i = 0; i < n; i++) y[i] = Gaussian(rng);
                r = p.Process(y, 1e-6, 0, s);
                if (f == 0) single_spread = StdDev(r.Magnitude.Skip(10).Take(1000));
            }
            double avg_spread = StdDev(r.Magnitude.Skip(10).Take(1000));
            double mean_db = r.Magnitude.Skip(10).Take(1900).Average();
            double expected_db = 10 * Math.Log10(r.ENBW_Bins * 2.0 / n); // 1 Vrms white noise in one ENBW, single-sided
            Check("RMS averaging of 64 records: noise floor at its true level, spread ~1/8", r.Averages == 64 && Near(mean_db, expected_db, 0.3) && avg_spread < single_spread / 5,
                $"floor {mean_db:F2} dB (expected {expected_db:F2}), spread {single_spread:F2} -> {avg_spread:F2} dB");

            var hold = new Spectrum_Processor(); var hs = s with { Average_Mode = Spectrum_Average_Mode.Peak_Hold };
            var a = hold.Process(Tone(n, 100, 1.0), 1e-6, 0, hs).Magnitude[300];
            var b = hold.Process(Tone(n, 300, 0.5), 1e-6, 0, hs);
            Check("max hold keeps the earlier tone and adds the new one", Near(b.Magnitude[100], 0, 1e-6) && Near(b.Magnitude[300], -6.0206, 1e-3) && b.Averages == 2, $"{b.Magnitude[100]:F3} / {b.Magnitude[300]:F3} dB");

            var c = hold.Process(Tone(n, 300, 0.5), 1e-6, 0, hs with { Window = Spectrum_Window.Flat_Top });
            Check("changing the window restarts averaging", c.Averages == 1 && c.Magnitude[100] < -100);

            var off = new Spectrum_Processor();
            off.Process(Tone(n, 100, 1.0), 1e-6, 0, Spectrum_Settings.Default);
            var o2 = off.Process(Tone(n, 300, 1.0), 1e-6, 0, Spectrum_Settings.Default);
            Check("averaging off: each record stands alone", o2.Magnitude[100] < -100 && o2.Averages == 1);
        }

        // ---------- phase referenced to the trigger ----------
        {
            int n = 1000; double dt = 1e-6, phi = 0.7;
            double cycles = 50; double f = cycles / (n * dt);
            double t_first = -500 * dt; // trigger in the middle of the record
            var y = new double[n];
            for (int i = 0; i < n; i++) y[i] = Math.Sqrt(2) * Math.Cos(2 * Math.PI * f * (t_first + i * dt) + phi);
            var s = Spectrum_Settings.Default with { Compute_Phase = true, Phase_In_Degrees = false };
            var r = new Spectrum_Processor().Process(y, dt, t_first, s);
            Check("phase at the trigger: cos(2 pi f t + 0.7) reads 0.7 rad", Near(r.Phase[50], phi, 1e-9), $"{r.Phase[50]:F6}");
            var raw = new Spectrum_Processor().Process(y, dt, t_first, s with { Phase_Relative_To_Trigger = false, Phase_In_Degrees = true });
            double expected = Math.IEEERemainder(phi + 2 * Math.PI * f * t_first, 2 * Math.PI) * 180 / Math.PI;
            Check("phase at the first sample when not trigger referenced (degrees)", Near(raw.Phase[50], expected, 1e-6), $"{raw.Phase[50]:F4} vs {expected:F4}");
            Check("phase of bins below the threshold is 0", r.Phase[123] == 0 && r.Phase[0] == 0);
            var off = new Spectrum_Processor().Process(y, dt, t_first, Spectrum_Settings.Default);
            Check("no phase array when phase is off", off.Phase == null);
        }

        // ---------- buffers: double-buffered results, no allocations per record ----------
        {
            int n = 1 << 20; var y = Tone(n, 1234.5, 1.0);
            var p = new Spectrum_Processor();
            var s = Spectrum_Settings.Default with { Window = Spectrum_Window.Blackman_Harris, Average_Mode = Spectrum_Average_Mode.Power_Average, Compute_Phase = true };
            var r1 = p.Process(y, 1e-9, 0, s); var r2 = p.Process(y, 1e-9, 0, s); var r3 = p.Process(y, 1e-9, 0, s);
            Check("results alternate between two buffers (graph keeps the previous one)", !ReferenceEquals(r1.Magnitude, r2.Magnitude) && ReferenceEquals(r1.Magnitude, r3.Magnitude));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 5; k++) p.Process(y, 1e-9, 0, s);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            // Only Parallel.For bookkeeping inside the FFT (~10 KB); the old windows allocated ~50 MB per 1M-point record
            Check("steady state: no buffers allocated per 1M-point record", bytes / 5 < 32 * 1024, $"{bytes / 5:N0} bytes per record");
        }

        Long_Record_Tests(Check);
    }

    // ---------- long records (four-step FFT, lengths up to 2^29, display, peak tables) ----------
    static void Long_Record_Tests(Checker Check)
    {
        // Four-step real FFT vs an exactly computed DFT at a few bins
        foreach (int n in new[] { 1 << 22, 6_000_000, 3 << 21 })
        {
            var rng = new Random(n);
            var x = new double[n]; for (int i = 0; i < n; i++) x[i] = rng.NextDouble() - 0.5;
            var fft = new Real_FFT(n);
            var bins = new Complex[fft.Bins];
            fft.Forward(x, bins);
            double scale = 0; foreach (var b in bins) scale = Math.Max(scale, b.Magnitude);
            double err = 0;
            foreach (int f in new[] { 0, 1, 7, n / 3, n / 2 - 1, 123_457 })
            {
                double sr = 0, si = 0, cr = 0, ci = 0;
                for (int t = 0; t < n; t++)
                {
                    double ang = -2 * Math.PI * ((long)t * f % n) / n;
                    double yr = x[t] * Math.Cos(ang) - cr; double tr = sr + yr; cr = (tr - sr) - yr; sr = tr;
                    double yi = x[t] * Math.Sin(ang) - ci; double ti = si + yi; ci = (ti - si) - yi; si = ti;
                }
                err = Math.Max(err, (bins[f] - new Complex(sr, si)).Magnitude / scale);
            }
            Check($"four-step real FFT vs exact DFT (N={n:N0}, in place)", fft.Is_Large && err < 1e-12, $"relative error {err:E1}");
        }

        // Lengths
        Check("lengths: 500M whole record kept, 2^29 maximum, awkward long lengths padded a little to a fast length",
            Spectrum_Length.Resolve(Spectrum_Length.Whole_Record, 500_000_000) == 500_000_000
            && Spectrum_Length.Resolve(Spectrum_Length.Next_Power_Of_Two, 500_000_000) == 1 << 29
            && Spectrum_Length.Resolve(Spectrum_Length.Whole_Record, 600_000_000) == 1 << 29
            && Spectrum_Length.Resolve(Spectrum_Length.Whole_Record, 100_000_001) == 100_018_800
            && Spectrum_Length.Resolve(Spectrum_Length.Whole_Record, 2 * 1_048_583) == 2_099_520
            && Spectrum_Length.Resolve(Spectrum_Length.Whole_Record, 1_000_001) == 1_000_001,
            $"{Spectrum_Length.Resolve(0, 100_000_001):N0}, {Spectrum_Length.Resolve(0, 2 * 1_048_583):N0}");

        // A 50M-point record end to end: amplitude, frequency, RBW, phase at the trigger
        {
            int n = 50_000_000; double dt = 1e-9, f = 12_345_678.0, phi = 0.4, t0 = -n / 2 * dt;
            var y = new double[n];
            System.Threading.Tasks.Parallel.For(0, n / 1_000_000, c =>
            {
                for (int i = c * 1_000_000; i < (c + 1) * 1_000_000; i++) y[i] = Math.Sqrt(2) * Math.Cos(2 * Math.PI * f * (t0 + i * dt) + phi);
            });
            var r = new Spectrum_Processor().Process(y, dt, t0, Spectrum_Settings.Default with { Window = Spectrum_Window.Flat_Top, Compute_Phase = true, Phase_In_Degrees = false });
            double peak_f = r.Frequency[r.Max_Bin];
            Check("50M-point record: tone at 0 dBV within 0.01 dB, at its frequency, RBW = 3.77 fs/N",
                Math.Abs(r.Max) < 0.01 && Math.Abs(peak_f - f) <= r.Bin_Width && Near(r.RBW, 3.7702 * 1e9 / n, 0.01 * 1e9 / n) && r.Bins == n / 2,
                $"{r.Max:F4} dB at {peak_f:F1} Hz, RBW {r.RBW:F2} Hz");
            var h = new Spectrum_Processor().Process(y, dt, t0, Spectrum_Settings.Default with { Compute_Phase = true, Phase_In_Degrees = false, Phase_Threshold_dB = -20 });
            int bin = (int)Math.Round(f / h.Bin_Width);
            Check("50M-point record: phase at the trigger (on-bin tone)", Near(h.Phase[bin], phi, 1e-6), $"{h.Phase[bin]:F6} rad");

            // Display decimation keeps the tone and is a few thousand points
            var idx = new int[8194];
            int shown = Spectrum_Display.Peak_Indices(h.Magnitude, 0, h.Bins - 1, 4096, idx);
            bool tone_shown = false; for (int i = 0; i < shown; i++) if (idx[i] == h.Max_Bin) tone_shown = true;
            var (first, last) = Spectrum_Display.Visible_Range(h.Frequency, h.Bins, f - 1000, f + 1000);
            Check("display: 25M bins drawn as 4096 points with the tone kept; zoom range found by frequency",
                shown == 4096 && tone_shown && h.Frequency[first] < f - 1000 && h.Frequency[last] > f + 1000 && last - first <= 2000 / h.Bin_Width + 2,
                $"{shown} points, zoom bins {first}..{last}");

            // Peak tables
            var top = new int[10];
            int found = Peak_Search.Find_Peaks(h.Magnitude, 0, h.Bins, 5, -40, 10, top);
            Check("peak table on 25M bins: the tone is the largest peak", found >= 1 && top[0] == h.Max_Bin, $"{found} peaks, first at bin {top[0]}");
        }

        // Envelope keeps a one-sample glitch in a long record; windowed envelope is zero outside the FFT samples
        {
            int n = 3_000_000;
            var x = new double[n]; var y = new double[n];
            for (int i = 0; i < n; i++) { x[i] = i; y[i] = Math.Sin(i * 1e-3); }
            y[1_234_567] = 9;
            var ox = new double[8194]; var oy = new double[8194];
            int m = Spectrum_Display.Envelope(x, y, 0, n - 1, 4096, ox, oy);
            bool glitch = false, ascending = true;
            for (int i = 0; i < m; i++) { if (oy[i] == 9) glitch = true; if (i > 0 && ox[i] < ox[i - 1]) ascending = false; }
            var w = Window_Functions.Shape(Spectrum_Window.Hann, 1_000_000);
            int mw = Spectrum_Display.Envelope(x, y, 0, n - 1, 4096, ox, oy, w, 1_000_000);
            bool zero_outside = true; double inside = 0;
            for (int i = 0; i < mw; i++)
            {
                if (ox[i] < 1_000_000 || ox[i] >= 2_000_000) { if (oy[i] != 0) zero_outside = false; }
                else inside = Math.Max(inside, Math.Abs(oy[i]));
            }
            Check("waveform envelope: 3M samples as 8192 points, glitch kept, windowed view zero outside the FFT samples",
                m == 8192 && glitch && ascending && zero_outside && inside > 0.9, $"{m} points, windowed peak {inside:F3}");
        }

        // Peak search matches the rule the tables used (LINQ version) on random data
        {
            var rng = new Random(3);
            var y = Enumerable.Range(0, 20000).Select(_ => rng.NextDouble()).ToArray();
            var old = Old_Local_Maxima(y, 7, 0.5).OrderByDescending(t => t.Item2).ThenBy(t => t.Item1).Take(10).Select(t => t.Item1).ToArray();
            var top = new int[10];
            int found = Peak_Search.Find_Peaks(y, 0, y.Length, 7, 0.5, 10, top);
            var highest = Enumerable.Range(0, y.Length).OrderByDescending(i => y[i]).ThenBy(i => i).Take(10).ToArray();
            var top_h = new int[10];
            int found_h = Peak_Search.Find_Highest(y, 0, y.Length, 10, top_h);
            Check("peak search: same peaks as the old window rule (largest 10) and the same highest points",
                found == 10 && top.SequenceEqual(old) && found_h == 10 && top_h.SequenceEqual(highest));
        }

        // Color graded: a 2M-bin spectrum (dense path) marks the spike column from the floor to the spike
        {
            var p = new Persistence_Spectrum();
            p.Configure(500, 100, 0, 1000, -100, 0);
            var mag = Enumerable.Repeat(-50.0, 2_000_000).ToArray();
            mag[1_000_000] = -10; // at 500 Hz -> column 250
            p.Add_Spectrum(mag, 0, 1000.0 / 2_000_000);
            int Cells(int column) { int c = 0; for (int r = 0; r < 100; r++) if (p.Hits_At(r, column) > 0) c++; return c; }
            int spike_cells = Cells(250), flat_cells = Cells(100);
            bool spike = spike_cells >= 39 && spike_cells <= 42;  // -10 dB .. -50 dB = 40 dB = ~40 rows
            bool flat = flat_cells == 1;
            Check("color graded, 2M bins: spike column drawn from the floor up, flat columns one cell", spike && flat, $"spike column {spike_cells} cells, flat column {flat_cells}");
        }
    }

    // The LINQ local-maximum rule the peak tables used before (for comparison)
    static IEnumerable<Tuple<int, double>> Old_Local_Maxima(double[] source, int windowSize, double reference)
    {
        windowSize = windowSize - windowSize % 2 + 1;
        int half = windowSize / 2, index = 0;
        var before = new Queue<double>(Enumerable.Repeat(double.NegativeInfinity, half));
        var after = new Queue<double>(source.Take(half + 1));
        foreach (double d in source.Skip(half + 1).Concat(Enumerable.Repeat(double.NegativeInfinity, half + 1)))
        {
            double cur = after.Dequeue();
            if (before.All(x => cur > x) && after.All(x => cur >= x) && cur >= reference) yield return Tuple.Create(index, cur);
            before.Enqueue(cur); before.Dequeue(); after.Enqueue(d); index++;
        }
    }

    /// <summary>--huge: the full 500M-point case (needs ~5 GB): a 250M-point complex four-step FFT in place.</summary>
    public static void Huge(Checker Check)
    {
        int m = 250_000_000, bin = 123_456_789;
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var plan = Large_FFT.Create(m);
        var z = GC.AllocateUninitializedArray<Complex>(m);
        System.Threading.Tasks.Parallel.For(0, m / 1_000_000, c =>
        {
            for (int t = c * 1_000_000; t < (c + 1) * 1_000_000; t++) { double a = 2 * Math.PI * ((long)bin * t % m) / m; z[t] = new Complex(Math.Cos(a), Math.Sin(a)); }
        });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        plan.Forward(z);
        double peak = z[plan.Position(bin)].Magnitude, other = 0;
        foreach (int k in new[] { 0, 1, bin - 1, bin + 1, m - 1, 77_777_777 }) other = Math.Max(other, z[plan.Position(k)].Magnitude);
        Check($"500M-point FFT size: 250M-point complex FFT in place ({plan.N1} x {plan.N2}, {sw.Elapsed.TotalSeconds:F1} s, {Environment.ProcessorCount} cores)",
            Math.Abs(peak - m) < 1e-3 && other < 1e-6, $"|X| {peak:F3}, other bins < {other:E1}");
    }

    static double StdDev(IEnumerable<double> v)
    {
        var a = v.ToArray(); double m = a.Average();
        return Math.Sqrt(a.Sum(x => (x - m) * (x - m)) / a.Length);
    }

    static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
}
