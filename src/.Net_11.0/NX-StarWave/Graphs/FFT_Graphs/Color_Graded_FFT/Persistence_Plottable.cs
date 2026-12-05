using ScottPlot;
using ScottPlot.Plottable;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Color_Graded_FFT
{
    /// <summary>
    /// Draws the persistence display bitmap stretched over its frequency / magnitude range.
    /// The bitmap is built on the processing thread (Set_Pixels); the UI thread only draws it, so redraws
    /// stay cheap. This replaces ScottPlot's Heatmap.Update, which re-normalized and re-colored every cell
    /// on the UI thread on each redraw.
    /// </summary>
    internal sealed class Persistence_Plottable : IPlottable
    {
        public bool IsVisible { get; set; } = true;
        public int XAxisIndex { get; set; } = 0;
        public int YAxisIndex { get; set; } = 0;

        public double XMin { get; private set; } = 0;
        public double XMax { get; private set; } = 1;
        public double YMin { get; private set; } = 0;
        public double YMax { get; private set; } = 1;

        private readonly object Bitmap_Lock = new object();
        private Bitmap Display;

        /// <summary>Replaces the displayed image. Safe to call from a background thread.</summary>
        public void Set_Pixels(int[] argb, int columns, int rows, double x_Min, double x_Max, double y_Min, double y_Max)
        {
            var bmp = new Bitmap(columns, rows, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, columns, rows), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (data.Stride == columns * 4)
                {
                    Marshal.Copy(argb, 0, data.Scan0, columns * rows);
                }
                else
                {
                    for (int r = 0; r < rows; r++)
                    {
                        Marshal.Copy(argb, r * columns, data.Scan0 + r * data.Stride, columns);
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }

            Bitmap old;
            lock (Bitmap_Lock)
            {
                old = Display;
                Display = bmp;
                XMin = x_Min;
                XMax = x_Max;
                YMin = y_Min;
                YMax = y_Max;
            }
            old?.Dispose();
        }

        public void Render(PlotDimensions dims, Bitmap bmp, bool lowQuality = false)
        {
            lock (Bitmap_Lock)
            {
                if (Display == null || !IsVisible) return;

                using Graphics gfx = Graphics.FromImage(bmp);
                gfx.SetClip(new RectangleF(dims.DataOffsetX, dims.DataOffsetY, dims.DataWidth, dims.DataHeight));
                gfx.InterpolationMode = InterpolationMode.NearestNeighbor; //crisp cells, like a scope screen
                gfx.PixelOffsetMode = PixelOffsetMode.Half;

                float left = dims.GetPixelX(XMin);
                float right = dims.GetPixelX(XMax);
                float top = dims.GetPixelY(YMax);
                float bottom = dims.GetPixelY(YMin);

                using var attributes = new ImageAttributes();
                attributes.SetWrapMode(WrapMode.TileFlipXY); //avoids a faint border at the image edges

                gfx.DrawImage(Display,
                    new Rectangle((int)Math.Round(left), (int)Math.Round(top), (int)Math.Round(right - left), (int)Math.Round(bottom - top)),
                    0, 0, Display.Width, Display.Height, GraphicsUnit.Pixel, attributes);
            }
        }

        public AxisLimits GetAxisLimits() => new AxisLimits(XMin, XMax, YMin, YMax);

        public LegendItem[] GetLegendItems() => Array.Empty<LegendItem>();

        public void ValidateData(bool deep = false) { }

        public void Dispose_Bitmap()
        {
            lock (Bitmap_Lock)
            {
                Display?.Dispose();
                Display = null;
            }
        }
    }
}
