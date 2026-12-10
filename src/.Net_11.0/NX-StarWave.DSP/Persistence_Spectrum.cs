using System;
using System.Numerics;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Digital-phosphor style (color graded) spectrum display, like the persistence / DPX spectrum views on
    /// oscilloscopes and real-time spectrum analyzers.
    ///
    /// Every spectrum is rasterized into a fixed grid of display cells (Columns x Rows) as a connected trace.
    /// Each cell counts how often a trace passed through it, and the counts fade over time (variable persistence)
    /// or accumulate forever (infinite persistence). Frequently hit cells are drawn hot, rare events stay visible
    /// as faint, cool colors.
    ///
    /// The grid size is independent of the FFT size, so memory and rendering cost stay constant
    /// (1000 x 400 cells = 1.6 MB) no matter how many points the waveform has.
    /// </summary>
    public sealed class Persistence_Spectrum
    {
        public int Columns { get; private set; }
        public int Rows { get; private set; }
        public double Frequency_Min { get; private set; }
        public double Frequency_Max { get; private set; }
        public double Magnitude_Min { get; private set; }
        public double Magnitude_Max { get; private set; }

        /// <summary>Number of spectra drawn since the last Clear().</summary>
        public long Spectra_Count { get; private set; }

        //Hit counts, row-major, row 0 = Magnitude_Max (top of the display)
        private float[] Hits = Array.Empty<float>();

        //Per-frame scratch: vertical extent of the trace in each column (in row units)
        private float[] Column_Top = Array.Empty<float>();
        private float[] Column_Bottom = Array.Empty<float>();

        public bool Is_Configured => Columns > 0 && Rows > 0;

        public void Configure(int columns, int rows, double frequency_Min, double frequency_Max, double magnitude_Min, double magnitude_Max)
        {
            if (columns < 2 || rows < 2) throw new ArgumentOutOfRangeException(nameof(columns), "Display needs at least 2 x 2 cells.");
            if (!(frequency_Max > frequency_Min)) throw new ArgumentException("Frequency range is empty.");
            if (!(magnitude_Max > magnitude_Min)) throw new ArgumentException("Magnitude range is empty.");

            if (columns != Columns || rows != Rows)
            {
                Hits = new float[columns * rows];
                Column_Top = new float[columns];
                Column_Bottom = new float[columns];
            }
            Columns = columns;
            Rows = rows;
            Frequency_Min = frequency_Min;
            Frequency_Max = frequency_Max;
            Magnitude_Min = magnitude_Min;
            Magnitude_Max = magnitude_Max;
            Clear();
        }

        public void Clear()
        {
            Array.Clear(Hits);
            Spectra_Count = 0;
        }

        /// <summary>
        /// Draws one spectrum. Bins are at frequency first_Bin_Hz + i * bin_Width_Hz.
        /// Consecutive bins are joined with line segments, so the trace has no gaps when the spectrum
        /// is sparser than the display (zoomed in) and keeps every peak when it is denser (min/max per column).
        /// </summary>
        public void Add_Spectrum(ReadOnlySpan<double> magnitude, double first_Bin_Hz, double bin_Width_Hz)
        {
            if (!Is_Configured || magnitude.Length < 2 || !(bin_Width_Hz > 0)) return;

            Column_Top.AsSpan().Fill(float.PositiveInfinity);
            Column_Bottom.AsSpan().Fill(float.NegativeInfinity);

            double x_Scale = Columns / (Frequency_Max - Frequency_Min);   //display columns per Hz
            double y_Scale = (Rows - 1) / (Magnitude_Max - Magnitude_Min); //display rows per magnitude unit

            //Only visit bins that can reach the display (plus one on each side to draw the joining segment)
            int first = Math.Max(0, (int)Math.Floor((Frequency_Min - first_Bin_Hz) / bin_Width_Hz) - 1);
            int last = Math.Min(magnitude.Length - 1, (int)Math.Ceiling((Frequency_Max - first_Bin_Hz) / bin_Width_Hz) + 1);
            if (first >= last) return;

            if (last - first > 8L * Columns)
            {
                // Many bins per column (long FFTs: up to 250M bins): each column's extent is the min..max of the bins in
                // it plus its two neighbours (the joining segments), found in parallel instead of drawing every segment
                Add_Dense(magnitude, first, last, first_Bin_Hz, bin_Width_Hz, x_Scale, y_Scale);
                goto count_hits;
            }

            double prev_X = (first_Bin_Hz + first * bin_Width_Hz - Frequency_Min) * x_Scale;
            double prev_Y = To_Row(magnitude[first], y_Scale);

            for (int i = first + 1; i <= last; i++)
            {
                double x = (first_Bin_Hz + i * bin_Width_Hz - Frequency_Min) * x_Scale;
                double y = To_Row(magnitude[i], y_Scale);
                Draw_Segment(prev_X, prev_Y, x, y);
                prev_X = x;
                prev_Y = y;
            }

            count_hits:
            //Each column the trace passed through gets one hit per covered cell (a cell counts once per spectrum)
            int columns = Columns;
            int max_Row = Rows - 1;
            for (int c = 0; c < columns; c++)
            {
                float top = Column_Top[c];
                if (float.IsPositiveInfinity(top)) continue;
                int r0 = Math.Clamp((int)MathF.Round(top), 0, max_Row);
                int r1 = Math.Clamp((int)MathF.Round(Column_Bottom[c]), 0, max_Row);
                for (int r = r0, index = r0 * columns + c; r <= r1; r++, index += columns)
                {
                    Hits[index] += 1f;
                }
            }
            Spectra_Count++;
        }

        private unsafe void Add_Dense(ReadOnlySpan<double> magnitude, int first, int last, double first_Bin_Hz, double bin_Width_Hz, double x_Scale, double y_Scale)
        {
            fixed (double* p = magnitude)
            {
                IntPtr ptr = (IntPtr)p;
                void Column(int c)
                {
                    double* m = (double*)ptr;
                    double f0 = Frequency_Min + c / x_Scale, f1 = Frequency_Min + (c + 1) / x_Scale;
                    long i0 = (long)Math.Ceiling((f0 - first_Bin_Hz) / bin_Width_Hz) - 1;
                    long i1 = (long)Math.Ceiling((f1 - first_Bin_Hz) / bin_Width_Hz);
                    i0 = Math.Max(i0, first);
                    i1 = Math.Min(i1, last);
                    if (i1 < i0) return;
                    double max = double.NegativeInfinity, min = double.PositiveInfinity;
                    for (long i = i0; i <= i1; i++)
                    {
                        double v = m[i];
                        if (v > max) max = v;
                        if (v < min) min = v;
                    }
                    if (max < min) return; // all NaN
                    Column_Top[c] = (float)To_Row(max, y_Scale);
                    Column_Bottom[c] = (float)To_Row(min, y_Scale);
                }
                if (last - first > 1 << 20) System.Threading.Tasks.Parallel.For(0, Columns, Column);
                else for (int c = 0; c < Columns; c++) Column(c);
            }
        }

        private double To_Row(double value, double y_Scale)
        {
            if (double.IsNaN(value)) return double.NaN;
            //Row 0 is the top (Magnitude_Max); values outside the range are pinned to the edges like a scope screen
            return Math.Clamp((Magnitude_Max - value) * y_Scale, 0, Rows - 1);
        }

        //Extends each column's vertical extent by the part of the segment (x0,y0)-(x1,y1) that lies inside it
        private void Draw_Segment(double x0, double y0, double x1, double y1)
        {
            if (double.IsNaN(y0) || double.IsNaN(y1)) return;
            if (x1 < 0 || x0 >= Columns) return;

            double dx = x1 - x0;
            int c0 = Math.Max(0, (int)Math.Floor(x0));
            int c1 = Math.Min(Columns - 1, (int)Math.Floor(x1));
            for (int c = c0; c <= c1; c++)
            {
                //Clip the segment to this column's horizontal span [c, c+1)
                double xa = Math.Max(x0, c), xb = Math.Min(x1, c + 1);
                double ya = dx > 0 ? y0 + (y1 - y0) * (xa - x0) / dx : y0;
                double yb = dx > 0 ? y0 + (y1 - y0) * (xb - x0) / dx : y1;
                float lo = (float)Math.Min(ya, yb), hi = (float)Math.Max(ya, yb);
                if (lo < Column_Top[c]) Column_Top[c] = lo;
                if (hi > Column_Bottom[c]) Column_Bottom[c] = hi;
            }
        }

        /// <summary>Fades every cell by exp(-elapsed / persistence), independent of the acquisition rate.</summary>
        public void Decay(double elapsed_Seconds, double persistence_Seconds)
        {
            if (!(elapsed_Seconds > 0) || !(persistence_Seconds > 0)) return;
            float factor = (float)Math.Exp(-elapsed_Seconds / persistence_Seconds);
            Scale(factor);
        }

        public void Scale(float factor)
        {
            Span<float> hits = Hits;
            int i = 0;
            if (Vector.IsHardwareAccelerated)
            {
                var f = new Vector<float>(factor);
                int width = Vector<float>.Count;
                for (; i <= hits.Length - width; i += width)
                {
                    (new Vector<float>(hits.Slice(i, width)) * f).CopyTo(hits.Slice(i, width));
                }
            }
            for (; i < hits.Length; i++) hits[i] *= factor;
        }

        public float Maximum_Hits()
        {
            float max = 0;
            foreach (float h in Hits) if (h > max) max = h;
            return max;
        }

        public float Hits_At(int row, int column) => Hits[row * Columns + column];

        /// <summary>
        /// Writes the display as 32-bit ARGB pixels (row-major, Columns x Rows) using a 256-entry color table.
        /// Empty cells become fully transparent so the plot background and graticule show through.
        /// Same intensity mapping as Fill_Intensity.
        /// </summary>
        public void Fill_Pixels(int[] argb, int[] palette_256, bool log_Scale, double? clip_Min_Hits = null, double? clip_Max_Hits = null, double hide_Below = 0)
        {
            if (argb.Length < Rows * Columns) throw new ArgumentException("Pixel buffer is smaller than Rows * Columns.");
            if (palette_256.Length != 256) throw new ArgumentException("Palette must have 256 entries.");

            double lo = clip_Min_Hits ?? 0;
            double hi = clip_Max_Hits ?? Maximum_Hits();
            if (!(hi > lo)) hi = lo + 1;
            const double Empty = 1e-3;

            //Precompute the hit count where each of the 256 colors starts, so the inner loop is a lookup
            //instead of a logarithm per cell
            var threshold = new float[257];
            for (int i = 0; i <= 256; i++)
            {
                double v = Math.Max(i / 256.0, hide_Below);
                double h = log_Scale ? Math.Exp(Math.Log(1 + lo) + v * (Math.Log(1 + hi) - Math.Log(1 + lo))) - 1 : lo + v * (hi - lo);
                threshold[i] = (float)h;
            }
            float visible_From = (float)Math.Max(Math.Max(lo, Empty), threshold[0]);

            var hits = Hits;
            int count = Rows * Columns;
            for (int i = 0; i < count; i++)
            {
                float h = hits[i];
                if (h <= visible_From || (h <= lo))
                {
                    argb[i] = 0;
                    continue;
                }
                //Binary search the color band (8 steps)
                int a = 0, b = 256;
                while (b - a > 1)
                {
                    int mid = (a + b) >> 1;
                    if (h >= threshold[mid]) a = mid; else b = mid;
                }
                argb[i] = palette_256[a];
            }
        }

        /// <summary>
        /// Converts hit counts to display intensities (0..1) in target[row, column]. Cells with no (or almost no)
        /// hits become null, which the plot draws as the plain background.
        /// </summary>
        /// <param name="log_Scale">Logarithmic intensity, so single rare events stay visible next to the dominant trace.</param>
        /// <param name="clip_Min_Hits">Hits at or below this are treated as empty (null = auto: 0).</param>
        /// <param name="clip_Max_Hits">Hits at or above this get the hottest color (null = auto: current maximum).</param>
        /// <param name="hide_Below">Intensities below this fraction (0..1) are hidden.</param>
        public void Fill_Intensity(double?[,] target, bool log_Scale, double? clip_Min_Hits = null, double? clip_Max_Hits = null, double hide_Below = 0)
        {
            if (target.GetLength(0) != Rows || target.GetLength(1) != Columns)
                throw new ArgumentException("Target array must be [Rows, Columns].");

            double lo = clip_Min_Hits ?? 0;
            double hi = clip_Max_Hits ?? Maximum_Hits();
            if (!(hi > lo)) hi = lo + 1;

            double log_Lo = Math.Log(1 + lo);
            double log_Span = Math.Log(1 + hi) - log_Lo;
            double lin_Span = hi - lo;
            const double Empty = 1e-3; //a fully faded cell (below 0.001 hits) counts as empty

            int columns = Columns;
            for (int r = 0; r < Rows; r++)
            {
                int row_Start = r * columns;
                for (int c = 0; c < columns; c++)
                {
                    double h = Hits[row_Start + c];
                    if (h <= lo || h < Empty)
                    {
                        target[r, c] = null;
                        continue;
                    }
                    double v = log_Scale ? (Math.Log(1 + h) - log_Lo) / log_Span : (h - lo) / lin_Span;
                    if (v > 1) v = 1;
                    target[r, c] = v < hide_Below ? (double?)null : v;
                }
            }
        }
    }
}
