using System;
using System.Collections.Concurrent;
using System.Numerics;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>One computed spectrum. Bins values in each array (the arrays are exactly Bins long).</summary>
    public sealed class Spectrum_Result
    {
        public int Bins { get; internal set; }
        /// <summary>Bin frequencies, k * Sample_Rate / Fft_Length.</summary>
        public double[] Frequency { get; internal set; } = Array.Empty<double>();
        /// <summary>RMS magnitude in the requested units (dB rms or linear rms), averaged if averaging is on.</summary>
        public double[] Magnitude { get; internal set; } = Array.Empty<double>();
        /// <summary>Phase of the latest record (degrees or radians); null when phase is off.</summary>
        public double[] Phase { get; internal set; }

        public double Sample_Rate { get; internal set; }
        public int Fft_Length { get; internal set; }
        /// <summary>Record samples that went into the FFT (the rest of Fft_Length is zero padding).</summary>
        public int Samples_Used { get; internal set; }
        /// <summary>Index of the first record sample used (non-zero when the FFT is shorter than the record).</summary>
        public int First_Sample { get; internal set; }
        public bool Zero_Padded => Fft_Length > Samples_Used;
        /// <summary>Spacing of the bins, Sample_Rate / Fft_Length.</summary>
        public double Bin_Width { get; internal set; }
        /// <summary>Resolution bandwidth: the window's noise bandwidth, ENBW * Sample_Rate / Samples_Used.</summary>
        public double RBW { get; internal set; }
        public double ENBW_Bins { get; internal set; }
        public Spectrum_Window Window { get; internal set; }
        public Spectrum_Units Units { get; internal set; }
        /// <summary>Spectra in the average (1 when averaging is off).</summary>
        public long Averages { get; internal set; }
        public double Max { get; internal set; }
        public double Min { get; internal set; }
        /// <summary>Index of the largest bin.</summary>
        public int Max_Bin { get; internal set; }
    }

    /// <summary>
    /// Turns waveform records into single-sided RMS spectra the way an oscilloscope's FFT math does, for every FFT
    /// window in the application:
    ///   1. take the samples for the chosen FFT length (the middle of the record when the FFT is shorter, zero
    ///      padding when it is longer),
    ///   2. apply the window (computed on the fly, no window array),
    ///   3. real-input FFT of any length (in-place four-step FFT from 2M points),
    ///   4. scale so a sine reads its RMS value whatever the window or padding (|X| / sum(w), times sqrt(2) above DC),
    ///   5. average in power (RMS averaging) or max hold,
    ///   6. convert to dB or linear, and phase referenced to the trigger.
    /// Steps 4-6 run in parallel over blocks of bins, straight from the FFT buffer.
    ///
    /// Memory is planned once per length and reused: no per-record allocations once the length is stable. For a
    /// 500M-point record (250M bins) it is the FFT buffer (4 GB), the magnitude (2 GB) and the frequency axis (2 GB),
    /// plus 2 GB each for phase and averaging when they are on.
    ///
    /// Results are double-buffered up to Double_Buffer_Bins bins: the arrays returned by one call are not written
    /// again until the call after next, so a graph can keep drawing the previous spectrum while the next one is
    /// computed. Larger spectra use one set of arrays (a second set would cost gigabytes); show them through a
    /// decimated copy (Spectrum_Display). The frequency array is never written after it is returned (a new one is
    /// made when the length or rate changes). Not thread-safe: one processor per window (one processing thread).
    /// </summary>
    public sealed class Spectrum_Processor
    {
        /// <summary>Largest spectrum that is double-buffered (4M bins = 32 MB per array).</summary>
        public const int Double_Buffer_Bins = 1 << 22;

        private const int Chunk = 1 << 15;

        private Real_FFT Fft;
        private Window_Shape Window_;
        private Spectrum_Window Window_Requested;
        private readonly Spectrum_Averager Averager = new Spectrum_Averager();

        private readonly Spectrum_Result[] Results = { new Spectrum_Result(), new Spectrum_Result() };
        private int Next_Result;

        // Shared frequency axis (immutable once handed out)
        private double[] Frequency_Axis = Array.Empty<double>();
        private int Frequency_Length = -1;
        private double Frequency_Rate;

        // Per-block scratch and results
        private readonly ConcurrentBag<Complex[]> Scratch = new ConcurrentBag<Complex[]>();
        private double[] Block_Max = Array.Empty<double>(), Block_Min = Array.Empty<double>();
        private int[] Block_Max_Bin = Array.Empty<int>();

        // What the running average was built from; any change restarts it.
        private Spectrum_Window Avg_Window;
        private int Avg_Fft_Length = -1, Avg_Used = -1, Avg_Count;
        private Spectrum_Average_Mode Avg_Mode;
        private double Avg_Rate;

        /// <summary>The window used by the last Process call (null before the first).</summary>
        public Window_Shape Window => Window_;

        /// <summary>Restarts averaging / max hold (e.g. a "Clear" button).</summary>
        public void Reset_Average() => Averager.Reset();

        /// <summary>Frees every buffer (the next Process plans again). Call when the window closes.</summary>
        public void Release()
        {
            Fft = null;
            Window_ = null;
            Averager.Release();
            foreach (var r in Results) { r.Magnitude = Array.Empty<double>(); r.Phase = null; r.Frequency = Array.Empty<double>(); }
            Frequency_Axis = Array.Empty<double>();
            Frequency_Length = -1;
            Scratch.Clear();
        }

        /// <summary>
        /// Computes the spectrum of one record.
        /// </summary>
        /// <param name="samples">The record's Y values.</param>
        /// <param name="sample_Interval">Time between samples (Total_Time / Data_Points).</param>
        /// <param name="record_Start_Time">Time of the first sample relative to the trigger (for trigger-referenced phase).</param>
        public Spectrum_Result Process(ReadOnlySpan<double> samples, double sample_Interval, double record_Start_Time, Spectrum_Settings settings)
        {
            try
            {
                return Process_Record(samples, sample_Interval, record_Start_Time, settings);
            }
            catch (OutOfMemoryException)
            {
                // Free what was planned so the application keeps working, and say what was asked for
                int length = Spectrum_Length.Resolve((settings ?? Spectrum_Settings.Default).Fft_Length, Math.Max(2, samples.Length));
                Release();
                GC.Collect();
                throw new OutOfMemoryException($"Not enough memory for a {length:N0}-point FFT (about {Memory_Needed(length, settings) / 1e9:F1} GB). Choose a shorter FFT length.");
            }
        }

        /// <summary>Bytes the processor needs for an FFT of this length with these settings (the record itself not included).</summary>
        public static long Memory_Needed(int fft_Length, Spectrum_Settings settings)
        {
            settings ??= Spectrum_Settings.Default;
            long bins = fft_Length / 2;
            long bytes = 16 * (long)((fft_Length & 1) == 0 ? fft_Length / 2 : fft_Length); // FFT buffer
            int arrays = 2;                                                                  // magnitude, frequency
            if (settings.Compute_Phase) arrays++;
            if (settings.Average_Mode != Spectrum_Average_Mode.Off) arrays++;
            if (bins <= Double_Buffer_Bins) arrays += settings.Compute_Phase ? 2 : 1;         // second result set
            return bytes + 8 * bins * arrays;
        }

        private Spectrum_Result Process_Record(ReadOnlySpan<double> samples, double sample_Interval, double record_Start_Time, Spectrum_Settings settings)
        {
            settings ??= Spectrum_Settings.Default;
            int n = samples.Length;
            if (n < 2) throw new ArgumentException("A spectrum needs at least 2 samples.");
            if (!(sample_Interval > 0) || double.IsInfinity(sample_Interval)) throw new ArgumentException("The sample interval must be positive.");

            // 1. FFT length and the samples that go in
            int length = Spectrum_Length.Resolve(settings.Fft_Length, n);
            int used = Math.Min(n, length);
            int first = (n - used) / 2; // shorter FFT: the middle of the record, where the trigger usually is
            var segment = samples.Slice(first, used);

            if (Fft == null || Fft.Length != length)
            {
                Fft = null; // let the old plan go before the new one is allocated
                Fft = new Real_FFT(length);
            }
            if (Window_ == null || Window_.Length != used || Window_Requested != settings.Window)
            {
                Window_ = Window_Functions.Shape(settings.Window, used);
                Window_Requested = settings.Window;
            }

            // 2-3. window and FFT (padding = zeros past `used`)
            Fft.Load(segment, Window_);
            Fft.Transform();
            int bins = Fft.Bins;

            // Output buffers
            int slot;
            if (bins > Double_Buffer_Bins)
            {
                slot = 0;
                Next_Result = 0;
                var other = Results[1]; // a second huge set would cost gigabytes
                other.Magnitude = Array.Empty<double>(); other.Phase = null; other.Frequency = Array.Empty<double>(); other.Bins = 0;
            }
            else
            {
                slot = Next_Result;
                Next_Result ^= 1;
            }
            var r = Results[slot];
            if (r.Magnitude.Length != bins)
            {
                r.Magnitude = Array.Empty<double>();
                r.Magnitude = GC.AllocateUninitializedArray<double>(bins);
            }
            if (settings.Compute_Phase)
            {
                if (r.Phase == null || r.Phase.Length != bins) { r.Phase = null; r.Phase = GC.AllocateUninitializedArray<double>(bins); }
            }
            else r.Phase = null;

            double rate = 1.0 / sample_Interval;
            if (Frequency_Length != length || Frequency_Rate != rate || Frequency_Axis.Length != bins)
            {
                // New array (the old one may still be on screen); filled in parallel for long spectra
                var f = GC.AllocateUninitializedArray<double>(bins);
                double df = rate / length;
                For_Blocks(bins, (k0, k1) => { for (int k = k0; k < k1; k++) f[k] = k * df; });
                Frequency_Axis = f;
                Frequency_Length = length;
                Frequency_Rate = rate;
            }
            r.Frequency = Frequency_Axis;

            // 5. averaging state
            if (Avg_Mode != settings.Average_Mode || Avg_Count != settings.Average_Count || Avg_Window != settings.Window
                || Avg_Fft_Length != length || Avg_Used != used || Avg_Rate != rate)
            {
                Averager.Reset();
                Avg_Mode = settings.Average_Mode; Avg_Count = settings.Average_Count; Avg_Window = settings.Window;
                Avg_Fft_Length = length; Avg_Used = used; Avg_Rate = rate;
            }
            Averager.Begin(bins, settings.Average_Mode, settings.Average_Count);

            // 4-6 per block of bins, in parallel
            int blocks = (bins + Chunk - 1) / Chunk;
            if (Block_Max.Length < blocks)
            {
                Block_Max = new double[blocks]; Block_Min = new double[blocks]; Block_Max_Bin = new int[blocks];
            }
            var mag_all = r.Magnitude;
            var phase_all = r.Phase;
            double sum_w = Window_.Sum;
            double dc_scale = 1.0 / (sum_w * sum_w), ac_scale = 2.0 * dc_scale;
            bool db = settings.Units == Spectrum_Units.dB_rms;
            const double Floor = Spectrum_Scaling.Minimum_Rms * Spectrum_Scaling.Minimum_Rms;
            bool want_phase = settings.Compute_Phase;
            // Bins quieter than the threshold (on this record, not the average) get phase 0.
            double threshold = Math.Pow(10, settings.Phase_Threshold_dB / 20.0) * sum_w / Math.Sqrt(2.0);
            double threshold_sq = threshold * threshold;
            double t0 = settings.Phase_Relative_To_Trigger ? record_Start_Time + first * sample_Interval : 0;
            // phase shift per bin from the first sample to t = 0, as a fraction of a turn (kept small for accuracy)
            double turns_per_bin = t0 * rate / length;
            double to_unit = settings.Phase_In_Degrees ? 180.0 / Math.PI : 1.0;
            var fft = Fft;
            var averager = Averager;
            var mode = settings.Average_Mode;

            void Block(int b)
            {
                int k0 = b * Chunk, count = Math.Min(Chunk, bins - k0);
                Complex[] x_buf = Scratch.TryTake(out var got) ? got : new Complex[Chunk];
                var X = x_buf.AsSpan(0, count);
                fft.Get_Bins(k0, X);
                var mag = mag_all.AsSpan(k0, count);
                for (int i = 0; i < count; i++)
                {
                    double re = X[i].Real, im = X[i].Imaginary;
                    mag[i] = (re * re + im * im) * (k0 + i == 0 ? dc_scale : ac_scale);
                }
                averager.Apply_Range(k0, mag);
                double max = double.NegativeInfinity, min = double.PositiveInfinity;
                int max_bin = k0;
                for (int i = 0; i < count; i++)
                {
                    double p = mag[i];
                    double v = db ? 10.0 * Math.Log10(p > Floor ? p : Floor) : Math.Sqrt(p);
                    mag[i] = v;
                    if (v > max) { max = v; max_bin = k0 + i; }
                    if (v < min) min = v;
                }
                Block_Max[b] = max; Block_Min[b] = min; Block_Max_Bin[b] = max_bin;
                if (want_phase)
                {
                    var phase = phase_all.AsSpan(k0, count);
                    for (int i = 0; i < count; i++)
                    {
                        int k = k0 + i;
                        double re = X[i].Real, im = X[i].Imaginary;
                        if (k == 0 || re * re + im * im < threshold_sq) { phase[i] = 0; continue; }
                        double turns = turns_per_bin * k;
                        turns -= Math.Round(turns);
                        double ph = Math.Atan2(im, re) - 2 * Math.PI * turns;
                        ph = Math.IEEERemainder(ph, 2 * Math.PI); // wrap to -pi..pi
                        phase[i] = ph * to_unit;
                    }
                }
                Scratch.Add(x_buf);
            }

            if (blocks == 1) Block(0);
            else Parallel.For(0, blocks, Block);
            averager.End();

            double max_all = double.NegativeInfinity, min_all = double.PositiveInfinity;
            int max_bin_all = 0;
            for (int b = 0; b < blocks; b++)
            {
                if (Block_Max[b] > max_all) { max_all = Block_Max[b]; max_bin_all = Block_Max_Bin[b]; }
                if (Block_Min[b] < min_all) min_all = Block_Min[b];
            }

            r.Bins = bins;
            r.Sample_Rate = rate;
            r.Fft_Length = length;
            r.Samples_Used = used;
            r.First_Sample = first;
            r.Bin_Width = rate / length;
            r.ENBW_Bins = Window_.ENBW_Bins;
            r.RBW = Window_.ENBW_Bins * rate / used;
            r.Window = Window_.Type;
            r.Units = settings.Units;
            r.Averages = settings.Average_Mode == Spectrum_Average_Mode.Off ? 1 : Averager.Count;
            r.Max = max_all;
            r.Min = min_all;
            r.Max_Bin = max_bin_all;
            return r;
        }

        // Runs body over [0, count) in blocks, in parallel when long
        private static void For_Blocks(int count, Action<int, int> body)
        {
            if (count <= Chunk) { body(0, count); return; }
            int blocks = (count + Chunk - 1) / Chunk;
            Parallel.For(0, blocks, b => body(b * Chunk, Math.Min(count, (b + 1) * Chunk)));
        }
    }
}
