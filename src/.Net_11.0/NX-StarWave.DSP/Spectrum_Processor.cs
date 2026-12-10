using System;
using System.Numerics;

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
    /// window in the application (they each had their own copy of this code):
    ///   1. take the samples for the chosen FFT length (the middle of the record when the FFT is shorter, zero
    ///      padding when it is longer),
    ///   2. apply the window,
    ///   3. real-input FFT of any length,
    ///   4. scale so a sine reads its RMS value whatever the window or padding (|X| / sum(w), times sqrt(2) above DC),
    ///   5. average in power (RMS averaging) or max hold,
    ///   6. convert to dB or linear, and phase referenced to the trigger.
    ///
    /// Memory is planned once per length and reused: no per-record allocations once the length is stable. Results
    /// are double-buffered: the arrays returned by one call are not written again until the call after next, so a
    /// graph can keep drawing the previous spectrum while the next one is computed. Not thread-safe: use one
    /// processor per window (one processing thread).
    /// </summary>
    public sealed class Spectrum_Processor
    {
        private Real_FFT Fft;
        private Complex[] Bins_Buffer = Array.Empty<Complex>();
        private double[] Input = Array.Empty<double>();
        private Window_Coefficients Window_;
        private Spectrum_Window Window_Requested;
        private readonly Spectrum_Averager Averager = new Spectrum_Averager();

        private readonly Spectrum_Result[] Results = { new Spectrum_Result(), new Spectrum_Result() };
        private readonly double[] Frequency_Key_Rate = new double[2];
        private readonly int[] Frequency_Key_Length = new int[2];
        private int Next_Result;

        // What the running average was built from; any change restarts it.
        private Spectrum_Window Avg_Window;
        private int Avg_Fft_Length = -1, Avg_Used = -1, Avg_Count;
        private Spectrum_Average_Mode Avg_Mode;
        private double Avg_Rate;

        private static readonly double Sqrt2 = Math.Sqrt(2.0);

        /// <summary>The window used by the last Process call (null before the first).</summary>
        public Window_Coefficients Window => Window_;

        /// <summary>Restarts averaging / max hold (e.g. a "Clear" button).</summary>
        public void Reset_Average() => Averager.Reset();

        /// <summary>
        /// Computes the spectrum of one record.
        /// </summary>
        /// <param name="samples">The record's Y values.</param>
        /// <param name="sample_Interval">Time between samples (Total_Time / Data_Points).</param>
        /// <param name="record_Start_Time">Time of the first sample relative to the trigger (for trigger-referenced phase).</param>
        public Spectrum_Result Process(ReadOnlySpan<double> samples, double sample_Interval, double record_Start_Time, Spectrum_Settings settings)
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
                Fft = new Real_FFT(length);
                if (Bins_Buffer.Length != Fft.Bins) Bins_Buffer = new Complex[Fft.Bins];
            }
            if (Window_ == null || Window_.Length != used || Window_Requested != settings.Window)
            {
                Window_ = Window_Functions.Create(settings.Window, used);
                Window_Requested = settings.Window;
            }

            // 2-3. window and FFT (padding = the FFT's implicit zeros past `used`)
            ReadOnlySpan<double> input;
            if (Window_.Values == null) input = segment;
            else
            {
                if (Input.Length < used) Input = new double[used];
                var w = Window_.Values;
                var buf = Input.AsSpan(0, used);
                for (int i = 0; i < used; i++) buf[i] = segment[i] * w[i];
                input = buf;
            }
            int bins = Fft.Bins;
            var X = Bins_Buffer.AsSpan(0, bins);
            Fft.Forward(input, X);

            // Output buffers (double-buffered)
            int slot = Next_Result;
            Next_Result ^= 1;
            var r = Results[slot];
            if (r.Magnitude.Length != bins)
            {
                r.Magnitude = new double[bins];
                r.Frequency = new double[bins];
                Frequency_Key_Length[slot] = -1;
            }
            if (settings.Compute_Phase)
            {
                if (r.Phase == null || r.Phase.Length != bins) r.Phase = new double[bins];
            }
            else r.Phase = null;

            double rate = 1.0 / sample_Interval;
            if (Frequency_Key_Length[slot] != length || Frequency_Key_Rate[slot] != rate)
            {
                double df = rate / length;
                var f = r.Frequency;
                for (int k = 0; k < bins; k++) f[k] = k * df;
                Frequency_Key_Length[slot] = length;
                Frequency_Key_Rate[slot] = rate;
            }

            // 4. power of a sine's RMS value: |X| / sum(w), times sqrt(2) above DC (DC is not split between +/- f)
            // (|X|^2 straight from re^2 + im^2: no square root per bin)
            var mag = r.Magnitude.AsSpan(0, bins);
            double dc_scale = 1.0 / (Window_.Sum * Window_.Sum), ac_scale = 2.0 * dc_scale;
            mag[0] = (X[0].Real * X[0].Real + X[0].Imaginary * X[0].Imaginary) * dc_scale;
            for (int k = 1; k < bins; k++)
            {
                double re = X[k].Real, im = X[k].Imaginary;
                mag[k] = (re * re + im * im) * ac_scale;
            }

            // 5. averaging in power
            if (Avg_Mode != settings.Average_Mode || Avg_Count != settings.Average_Count || Avg_Window != settings.Window
                || Avg_Fft_Length != length || Avg_Used != used || Avg_Rate != rate)
            {
                Averager.Reset();
                Avg_Mode = settings.Average_Mode; Avg_Count = settings.Average_Count; Avg_Window = settings.Window;
                Avg_Fft_Length = length; Avg_Used = used; Avg_Rate = rate;
            }
            Averager.Apply(mag, settings.Average_Mode, settings.Average_Count);

            // 6. units, max/min and phase
            const double Floor = Spectrum_Scaling.Minimum_Rms * Spectrum_Scaling.Minimum_Rms;
            bool db = settings.Units == Spectrum_Units.dB_rms;
            double max = double.NegativeInfinity, min = double.PositiveInfinity;
            int max_bin = 0;
            for (int k = 0; k < bins; k++)
            {
                double p = mag[k];
                double v = db ? 10.0 * Math.Log10(p > Floor ? p : Floor) : Math.Sqrt(p);
                mag[k] = v;
                if (v > max) { max = v; max_bin = k; }
                if (v < min) min = v;
            }

            if (settings.Compute_Phase)
            {
                var phase = r.Phase.AsSpan(0, bins);
                // Bins quieter than the threshold (on this record, not the average) get 0.
                double threshold = Math.Pow(10, settings.Phase_Threshold_dB / 20.0) * Window_.Sum / Sqrt2;
                double threshold_sq = threshold * threshold;
                double t0 = settings.Phase_Relative_To_Trigger ? record_Start_Time + first * sample_Interval : 0;
                double turn = 2 * Math.PI * t0 * rate / length; // phase shift per bin from the first sample to t = 0
                double to_unit = settings.Phase_In_Degrees ? 180.0 / Math.PI : 1.0;
                phase[0] = 0;
                for (int k = 1; k < bins; k++)
                {
                    Complex x = X[k];
                    if (x.Real * x.Real + x.Imaginary * x.Imaginary < threshold_sq) { phase[k] = 0; continue; }
                    double ph = Math.Atan2(x.Imaginary, x.Real) - turn * k;
                    ph = Math.IEEERemainder(ph, 2 * Math.PI); // wrap to -pi..pi
                    phase[k] = ph * to_unit;
                }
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
            r.Max = max;
            r.Min = min;
            r.Max_Bin = max_bin;
            return r;
        }
    }
}
