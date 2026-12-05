using MahApps.Metro.Controls;
using Microsoft.Win32;
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NodifyMath
{
    /// <summary>
    /// Save / copy an image of the node editor (and the draw-mode ink on top of it).
    ///
    /// Renders through a VisualBrush at the monitor's DPI, so nothing is moved or re-laid out (the old code called
    /// Measure/Arrange on the editor at (0, 0) and then nudged a grid row to undo it), the image is sharp on scaled
    /// displays, and the file format matches the extension chosen (it was always PNG data).
    /// </summary>
    public partial class NodifyMath_Window : MetroWindow
    {
        private void Right_ClickSave_NodeNetwork_Image(object sender, RoutedEventArgs e) => Save_Editor_Image(false);

        private void RightClick_Copy_NodeNetwork_Image(object sender, RoutedEventArgs e) => Copy_Editor_Image(false);

        /// <summary>The editor (plus the ink layer when draw mode is on) as a bitmap at screen resolution.</summary>
        private BitmapSource Capture_Editor(bool include_Ink)
        {
            double w = Nodify_Editor.ActualWidth, h = Nodify_Editor.ActualHeight;
            if (w < 1 || h < 1) throw new InvalidOperationException("The node editor is not visible.");
            var dpi = VisualTreeHelper.GetDpi(Nodify_Editor);
            var area = new Rect(0, 0, w, h);

            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Layer(Nodify_Editor, area), null, area);
                if (include_Ink && Draw_Canvas != null && Draw_Canvas.ActualWidth > 0)
                    dc.DrawRectangle(Layer(Draw_Canvas, new Rect(0, 0, Draw_Canvas.ActualWidth, Draw_Canvas.ActualHeight)), null,
                                     new Rect(0, 0, Draw_Canvas.ActualWidth, Draw_Canvas.ActualHeight));
            }
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY),
                                                96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static VisualBrush Layer(Visual v, Rect area) => new VisualBrush(v)
        {
            Stretch = Stretch.Fill,
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = area,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = area,
        };

        private void Save_Editor_Image(bool include_Ink)
        {
            try
            {
                var image = Capture_Editor(include_Ink);
                var dialog = new SaveFileDialog
                {
                    FileName = (include_Ink ? "Draw_Canvas_" : "NodifyMath_") + DateTime.Now.ToString("yyyy-MM-dd h-mm-ss tt") + ".png",
                    Filter = "PNG Files (*.png)|*.png|JPG Files (*.jpg, *.jpeg)|*.jpg;*.jpeg|BMP Files (*.bmp)|*.bmp",
                };
                if (dialog.ShowDialog(this) != true) return;

                BitmapEncoder encoder;
                BitmapSource frame = image;
                switch (Path.GetExtension(dialog.FileName).ToLowerInvariant())
                {
                    case ".jpg":
                    case ".jpeg":
                        encoder = new JpegBitmapEncoder { QualityLevel = 95 };
                        frame = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
                        break;
                    case ".bmp":
                        encoder = new BmpBitmapEncoder();
                        frame = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
                        break;
                    default:
                        encoder = new PngBitmapEncoder();
                        break;
                }
                encoder.Frames.Add(BitmapFrame.Create(frame));
                using (var stream = File.Create(dialog.FileName)) encoder.Save(stream);
                Insert_Log("Image saved to " + dialog.FileName, 0);
            }
            catch (Exception ex)
            {
                Insert_Log("Could not save the image: " + ex.Message, 1);
            }
        }

        private void Copy_Editor_Image(bool include_Ink)
        {
            try
            {
                var image = Capture_Editor(include_Ink);
                // The clipboard can be briefly locked by another program; one retry covers most cases.
                try { Clipboard.SetImage(image); }
                catch (System.Runtime.InteropServices.COMException) { System.Threading.Thread.Sleep(100); Clipboard.SetImage(image); }
                Insert_Log("Image copied to the clipboard.", 0);
            }
            catch (Exception ex)
            {
                Insert_Log("Could not copy the image: " + ex.Message, 1);
            }
        }
    }
}
