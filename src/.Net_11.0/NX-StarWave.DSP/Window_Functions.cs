using System;
using System.Collections.Generic;
using System.Threading.Tasks;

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

    /// <summary>A window as an array (small lengths, tests, display) plus the numbers needed to scale the spectrum.</summary>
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

        internal Window_Coefficients(Window_Shape shape)
        {
            Type = shape.Type;
            Length = shape.Length;
            Sum = shape.Sum;
            Sum_Of_Squares = shape.Sum_Of_Squares;
            if (!shape.Is_Rectangular)
            {
                Values = new double[shape.Length];
                shape.Fill(0, Values);
            }
        }
    }

    /// <summary>
    /// A window computed on demand (Fill), so even a 500M-point window takes no memory. The formulas are MathNet's
    /// (spectra are unchanged from earlier versions; checked to 1e-15 in the tests) plus a 5-term flat top. Values are
    /// generated in blocks of 256 by rotating a phasor that is recomputed exactly at the start of every block.
    /// </summary>
    public sealed class Window_Shape
    {
        private enum Kind { Rectangular, Cosine_Sum, Sine, Lanczos, Triangular }

        public Spectrum_Window Type { get; }
        public int Length { get; }
        public bool Is_Rectangular => Shape == Kind.Rectangular;
        public double Sum { get; }
        public double Sum_Of_Squares { get; }
        public double Coherent_Gain => Sum / Length;
        public double ENBW_Bins => Length * Sum_Of_Squares / (Sum * Sum);

        private readonly Kind Shape;
        private readonly double Alpha;            // angle step per sample
        private readonly double Span_D;           // n - 1 (symmetric) or n (periodic)
        private readonly double A0, A1, A2, A3, A4;

        private const int Block = 256;

        internal Window_Shape(Spectrum_Window type, int n)
        {
            if (n < 1) throw new ArgumentOutOfRangeException(nameof(n));
            Length = n;
            bool periodic = type is Spectrum_Window.Hamming_Periodic or Spectrum_Window.Hann_Periodic or Spectrum_Window.Lanczos_Periodic
                or Spectrum_Window.Cosine_Periodic or Spectrum_Window.Flat_Top;
            Span_D = periodic ? n : n - 1;
            Shape = Kind.Cosine_Sum;
            switch (type)
            {
                case Spectrum_Window.Hamming:
                case Spectrum_Window.Hamming_Periodic: A0 = 0.53836; A1 = 0.46164; break;
                case Spectrum_Window.Hann:
                case Spectrum_Window.Hann_Periodic: A0 = 0.5; A1 = 0.5; break;
                case Spectrum_Window.Blackman_Harris: A0 = 0.35875; A1 = 0.48829; A2 = 0.14128; A3 = 0.01168; break;
                case Spectrum_Window.Blackman_Nuttall: A0 = 0.3635819; A1 = 0.4891775; A2 = 0.1365995; A3 = 0.0106411; break;
                case Spectrum_Window.Flat_Top: A0 = 0.21557895; A1 = 0.41663158; A2 = 0.277263158; A3 = 0.083578947; A4 = 0.006947368; break;
                case Spectrum_Window.Lanczos:
                case Spectrum_Window.Lanczos_Periodic: Shape = Kind.Lanczos; break;
                case Spectrum_Window.Cosine:
                case Spectrum_Window.Cosine_Periodic: Shape = Kind.Sine; break;
                case Spectrum_Window.Triangular: Shape = Kind.Triangular; break;
                default: Shape = Kind.Rectangular; break;
            }
            // One sample (or 0/0 in the formula): just a rectangle, as before
            if (n == 1 || Span_D <= 0) Shape = Kind.Rectangular;
            Type = Shape == Kind.Rectangular ? Spectrum_Window.Rectangular : type;
            Alpha = Shape == Kind.Sine ? Math.PI / Span_D : 2 * Math.PI / Span_D;

            if (Shape == Kind.Rectangular)
            {
                Sum = n;
                Sum_Of_Squares = n;
                return;
            }
            // Sums in blocks (partial sums keep the rounding small); in parallel for long windows
            const int Chunk = 1 << 16;
            int chunks = (n + Chunk - 1) / Chunk;
            var sums = new double[chunks];
            var squares = new double[chunks];
            void Sum_Chunk(int c, double[] buf)
            {
                int start = c * Chunk, len = Math.Min(Chunk, n - start);
                var v = buf.AsSpan(0, len);
                Fill(start, v);
                double a = 0, b = 0;
                for (int i = 0; i < v.Length; i++) { a += v[i]; b += v[i] * v[i]; }
                sums[c] = a;
                squares[c] = b;
            }
            if (chunks == 1) Sum_Chunk(0, new double[n]);
            else Parallel.For(0, chunks, () => new double[Chunk], (c, _, buf) => { Sum_Chunk(c, buf); return buf; }, _ => { });
            double s = 0, s2 = 0;
            for (int c = 0; c < chunks; c++) { s += sums[c]; s2 += squares[c]; }
            Sum = s;
            Sum_Of_Squares = s2;
        }

        /// <summary>Writes w[start], w[start + 1], ... into dest (indices must be below Length).</summary>
        public void Fill(long start, Span<double> dest)
        {
            if (start < 0 || start + dest.Length > Length) throw new ArgumentOutOfRangeException(nameof(start));
            switch (Shape)
            {
                case Kind.Rectangular:
                    dest.Fill(1.0);
                    return;
                case Kind.Triangular:
                    {
                        double center = (Length - 1) / 2.0, half = Length / 2.0;
                        for (int i = 0; i < dest.Length; i++) dest[i] = 1.0 - Math.Abs((start + i - center) / half);
                        return;
                    }
            }

            (double step_sin, double step_cos) = Math.SinCos(Alpha);
            for (int b = 0; b < dest.Length; b += Block)
            {
                int end = Math.Min(dest.Length, b + Block);
                long i0 = start + b;
                (double s, double c) = Math.SinCos(Alpha * i0);
                for (int i = b; i < end; i++)
                {
                    double v;
                    switch (Shape)
                    {
                        case Kind.Cosine_Sum:
                            {
                                double c2 = 2 * c * c - 1, c3 = 2 * c * c2 - c, c4 = 2 * c * c3 - c2;
                                v = A0 - A1 * c + A2 * c2 - A3 * c3 + A4 * c4;
                                break;
                            }
                        case Kind.Sine:
                            v = s;
                            break;
                        default: // Lanczos: sinc(x), x = 2i/D - 1, sin(pi x) = -sin(2 pi i / D)
                            {
                                double x = 2.0 * (start + i) / Span_D - 1.0;
                                if (x == 0) v = 1.0;
                                else if (Math.Abs(x) < 0.05) v = Math.Sin(Math.PI * x) / (Math.PI * x); // exact near the middle (small divisor)
                                else v = -s / (Math.PI * x);
                                break;
                            }
                    }
                    dest[i] = v;
                    double nc = c * step_cos - s * step_sin;
                    s = s * step_cos + c * step_sin;
                    c = nc;
                }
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

        /// <summary>The window as an array (for small lengths, tests and display).</summary>
        public static Window_Coefficients Create(Spectrum_Window w, int n) => new Window_Coefficients(new Window_Shape(w, n));

        /// <summary>The window computed on demand (no array; what the spectrum processor uses).</summary>
        public static Window_Shape Shape(Spectrum_Window w, int n) => new Window_Shape(w, n);
    }
}
