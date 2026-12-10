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
            int n = 1000;
            var mathnet = new Dictionary<Spectrum_Window, double[]>
            {
                [Spectrum_Window.Hamming] = MathNet.Numerics.Window.Hamming(n),
                [Spectrum_Window.Hann] = MathNet.Numerics.Window.Hann(n),
                [Spectrum_Window.Hann_Periodic] = MathNet.Numerics.Window.HannPeriodic(n),
                [Spectrum_Window.Blackman_Harris] = MathNet.Numerics.Window.BlackmanHarris(n),
                [Spectrum_Window.Triangular] = MathNet.Numerics.Window.Triangular(n),
            };
            bool same = mathnet.All(kv => Window_Functions.Create(kv.Key, n).Values.Zip(kv.Value, (u, v) => Math.Abs(u - v)).Max() < 1e-15);
            Check("window coefficients match the previous MathNet windows", same);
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
    }

    static double StdDev(IEnumerable<double> v)
    {
        var a = v.ToArray(); double m = a.Average();
        return Math.Sqrt(a.Sum(x => (x - m) * (x - m)) / a.Length);
    }

    static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
}
