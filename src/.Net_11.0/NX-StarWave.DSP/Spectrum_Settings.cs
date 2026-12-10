using System;

namespace NX_StarWave.Signal_Processing
{
    public enum Spectrum_Units
    {
        /// <summary>dB of the channel unit, RMS (dBV rms for volts). 0 dB = 1 unit rms.</summary>
        dB_rms,
        /// <summary>Linear RMS (V rms for volts).</summary>
        Linear_rms,
    }

    public enum Spectrum_Average_Mode
    {
        Off,
        /// <summary>RMS (power) average: the mean of the first N spectra, then exponential with weight 1/N, like a scope.</summary>
        Power_Average,
        /// <summary>Maximum power seen in each bin since the last reset (max hold).</summary>
        Peak_Hold,
    }

    /// <summary>How long the FFT is.</summary>
    public static class Spectrum_Length
    {
        /// <summary>Use every sample of the record (bin width = 1 / record time).</summary>
        public const int Whole_Record = 0;
        /// <summary>Zero-pad the record up to the next power of two.</summary>
        public const int Next_Power_Of_Two = -1;

        /// <summary>Fixed lengths offered in the menus; shorter than the record uses its middle, longer zero-pads.</summary>
        public static readonly int[] Presets =
        {
            1 << 10, 1 << 11, 1 << 12, 1 << 13, 1 << 14, 1 << 15, 1 << 16, 1 << 17, 1 << 18, 1 << 19, 1 << 20, 1 << 21, 1 << 22,
        };

        /// <summary>Largest FFT the processor will run (keeps a typo from allocating gigabytes).</summary>
        public const int Maximum = 1 << 26;

        public static string Name(int setting) => setting switch
        {
            Whole_Record => "Whole record",
            Next_Power_Of_Two => "Zero-pad to power of 2",
            _ => setting >= 1 << 20 ? (setting >> 20) + "M points" : setting >= 1 << 10 ? (setting >> 10) + "k points" : setting + " points",
        };

        /// <summary>FFT length for a record of n samples.</summary>
        public static int Resolve(int setting, int n)
        {
            if (n < 2) return 2;
            int length = setting switch
            {
                Whole_Record => n,
                Next_Power_Of_Two => Next_Power(n),
                _ => setting,
            };
            return Math.Max(2, Math.Min(length, Maximum));
        }

        public static int Next_Power(int n)
        {
            int p = 1;
            while (p < n && p < Maximum) p <<= 1;
            return p;
        }
    }

    /// <summary>
    /// Everything that decides how a record becomes a spectrum. Immutable: a window builds a new one when a menu
    /// changes, so the processing thread never sees a half-updated set.
    /// </summary>
    public sealed record Spectrum_Settings
    {
        public Spectrum_Window Window { get; init; } = Spectrum_Window.Rectangular;
        public Spectrum_Units Units { get; init; } = Spectrum_Units.dB_rms;

        /// <summary>Spectrum_Length.Whole_Record, Spectrum_Length.Next_Power_Of_Two, or a fixed length.</summary>
        public int Fft_Length { get; init; } = Spectrum_Length.Whole_Record;

        public Spectrum_Average_Mode Average_Mode { get; init; } = Spectrum_Average_Mode.Off;
        public int Average_Count { get; init; } = 10;

        public bool Compute_Phase { get; init; }
        public bool Phase_In_Degrees { get; init; } = true;
        /// <summary>Bins below this level (dB rms) get phase 0, so noise doesn't fill the phase plot.</summary>
        public double Phase_Threshold_dB { get; init; } = -60;
        /// <summary>
        /// True: phase is measured from the trigger (t = 0), like a scope. False: from the first sample used.
        /// </summary>
        public bool Phase_Relative_To_Trigger { get; init; } = true;

        public static readonly Spectrum_Settings Default = new Spectrum_Settings();
    }
}
