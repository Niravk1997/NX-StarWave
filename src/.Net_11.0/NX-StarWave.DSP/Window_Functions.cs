using System;
using System.Collections.Generic;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// FFT windows. The numbers match the menu order every FFT window has always used (saved settings and the
    /// Anytime FFT pass them as integers); Flat_Top is new.
    /// </summary>
    public enum Spectrum_Window
    {
        Rectangular = 0,
        Hamming = 1,
        Hamming_Periodic = 2,
        Hann = 3,
        Hann_Periodic = 4,
        Blackman_Harris = 5,
        Blackman_Nuttall = 6,
        Lanczos = 7,
        Lanczos_Periodic = 8,
        Cosine = 9,
        Cosine_Periodic = 10,
        Triangular = 11,
        /// <summary>5-term flat top: the scope window for amplitude accuracy (under 0.01 dB scalloping).</summary>
        Flat_Top = 12,
    }

    /// <summary>A window of a given length plus the numbers needed to scale the spectrum correctly.</summary>
    public sealed class Window_Coefficients
    {
        public Spectrum_Window Type { get; }
        /// <summary>Null for the rectangular window (no multiply needed).</summary>
        public double[] Values { get; }
        public int Length { get; }
        /// <summary>Sum of the coefficients: a sine of amplitude A gives |X| = A * Sum / 2 at its bin.</summary>
        public double Sum { get; }
        public double Sum_Of_Squares { get; }

        /// <summary>Coherent gain, Sum / N (1 for rectangular, 0.5 for Hann).</summary>
        public double Coherent_Gain => Sum / Length;

        /// <summary>Equivalent noise bandwidth in bins: N * sum(w^2) / sum(w)^2 (1 rectangular, 1.5 Hann, ~3.77 flat top).</summary>
        public double ENBW_Bins => Length * Sum_Of_Squares / (Sum * Sum);

        internal Window_Coefficients(Spectrum_Window type, int length, double[] values)
        {
            Type = type;
            Length = length;
            Values = values;
            if (values == null)
            {
                Sum = length;
                Sum_Of_Squares = length;
            }
            else
            {
                double s = 0, s2 = 0;
                for (int i = 0; i < values.Length; i++) { s += values[i]; s2 += values[i] * values[i]; }
                Sum = s;
                Sum_Of_Squares = s2;
            }
        }
    }

    public static class Window_Functions
    {
        public static readonly IReadOnlyList<Spectrum_Window> All = (Spectrum_Window[])Enum.GetValues(typeof(Spectrum_Window));

        public static string Name(Spectrum_Window w) => w switch
        {
            Spectrum_Window.Rectangular => "Rectangular",
            Spectrum_Window.Hamming => "Hamming",
            Spectrum_Window.Hamming_Periodic => "Hamming Periodic",
            Spectrum_Window.Hann => "Hanning",
            Spectrum_Window.Hann_Periodic => "Hanning Periodic",
            Spectrum_Window.Blackman_Harris => "Blackman Harris",
            Spectrum_Window.Blackman_Nuttall => "Blackman Nuttall",
            Spectrum_Window.Lanczos => "Lanczos",
            Spectrum_Window.Lanczos_Periodic => "Lanczos Periodic",
            Spectrum_Window.Cosine => "Cosine",
            Spectrum_Window.Cosine_Periodic => "Cosine Periodic",
            Spectrum_Window.Triangular => "Triangular",
            Spectrum_Window.Flat_Top => "Flat Top",
            _ => w.ToString(),
        };

        /// <summary>Unknown numbers (e.g. from an old settings file) fall back to rectangular.</summary>
        public static Spectrum_Window From_Index(int index) =>
            Enum.IsDefined(typeof(Spectrum_Window), index) ? (Spectrum_Window)index : Spectrum_Window.Rectangular;

        /// <summary>
        /// Builds a window. The existing windows use MathNet's definitions, so spectra are unchanged from earlier
        /// versions; the flat top is the 5-term version used by oscilloscopes and spectrum analyzers.
        /// </summary>
        public static Window_Coefficients Create(Spectrum_Window w, int n)
        {
            if (n < 1) throw new ArgumentOutOfRangeException(nameof(n));
            double[] v = w switch
            {
                Spectrum_Window.Rectangular => null,
                Spectrum_Window.Hamming => MathNet.Numerics.Window.Hamming(n),
                Spectrum_Window.Hamming_Periodic => MathNet.Numerics.Window.HammingPeriodic(n),
                Spectrum_Window.Hann => MathNet.Numerics.Window.Hann(n),
                Spectrum_Window.Hann_Periodic => MathNet.Numerics.Window.HannPeriodic(n),
                Spectrum_Window.Blackman_Harris => MathNet.Numerics.Window.BlackmanHarris(n),
                Spectrum_Window.Blackman_Nuttall => MathNet.Numerics.Window.BlackmanNuttall(n),
                Spectrum_Window.Lanczos => MathNet.Numerics.Window.Lanczos(n),
                Spectrum_Window.Lanczos_Periodic => MathNet.Numerics.Window.LanczosPeriodic(n),
                Spectrum_Window.Cosine => MathNet.Numerics.Window.Cosine(n),
                Spectrum_Window.Cosine_Periodic => MathNet.Numerics.Window.CosinePeriodic(n),
                Spectrum_Window.Triangular => MathNet.Numerics.Window.Triangular(n),
                Spectrum_Window.Flat_Top => Flat_Top(n),
                _ => null,
            };
            // MathNet returns NaN for some windows at n = 1 (0/0); a single sample is just a rectangle.
            if (v != null && (n == 1 || double.IsNaN(v[0]))) v = null;
            return new Window_Coefficients(v == null ? Spectrum_Window.Rectangular : w, n, v);
        }

        /// <summary>Periodic 5-term flat top (same coefficients as MATLAB flattopwin).</summary>
        private static double[] Flat_Top(int n)
        {
            const double a0 = 0.21557895, a1 = 0.41663158, a2 = 0.277263158, a3 = 0.083578947, a4 = 0.006947368;
            var v = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = 2 * Math.PI * i / n;
                v[i] = a0 - a1 * Math.Cos(x) + a2 * Math.Cos(2 * x) - a3 * Math.Cos(3 * x) + a4 * Math.Cos(4 * x);
            }
            return v;
        }
    }
}
