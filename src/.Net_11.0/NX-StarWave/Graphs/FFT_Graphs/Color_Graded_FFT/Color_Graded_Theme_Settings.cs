using MahApps.Metro.Controls;
using System.Windows.Controls;

namespace Color_Graded_FFT
{
    public partial class Color_Graded_FFT_Plotter : MetroWindow
    {
        //Oscilloscope-style "temperature" palette: rare = blue, frequent = red, busiest = white
        private static readonly ScottPlot.Drawing.Colormap Scope_Persistence_Colormap = new ScottPlot.Drawing.Colormap(new Scope_Persistence_Palette());

        private sealed class Scope_Persistence_Palette : ScottPlot.Drawing.IColormap
        {
            public string Name => "Persistence (Scope)";

            public (byte r, byte g, byte b) GetRGB(byte value) => NX_StarWave.Signal_Processing.Persistence_Palette.Color_At(value);
        }

        private ScottPlot.Drawing.Colormap Spectrogram_Heatmap_Process_Config()
        {
            switch (Theme_HeatMap_SelectedIndex)
            {
                case 0:
                    return ScottPlot.Drawing.Colormap.Grayscale;
                case 1:
                    return ScottPlot.Drawing.Colormap.GrayscaleR;
                case 2:
                    return ScottPlot.Drawing.Colormap.Greens;
                case 3:
                    return ScottPlot.Drawing.Colormap.Haline;
                case 4:
                    return ScottPlot.Drawing.Colormap.Ice;
                case 5:
                    return ScottPlot.Drawing.Colormap.Inferno;
                case 6:
                    return ScottPlot.Drawing.Colormap.Jet;
                case 7:
                    return ScottPlot.Drawing.Colormap.Magma;
                case 8:
                    return ScottPlot.Drawing.Colormap.Matter;
                case 9:
                    return ScottPlot.Drawing.Colormap.Oxy;
                case 10:
                    return ScottPlot.Drawing.Colormap.Phase;
                case 11:
                    return ScottPlot.Drawing.Colormap.Plasma;
                case 12:
                    return ScottPlot.Drawing.Colormap.Rain;
                case 13:
                    return ScottPlot.Drawing.Colormap.Solar;
                case 14:
                    return ScottPlot.Drawing.Colormap.Speed;
                case 15:
                    return ScottPlot.Drawing.Colormap.Tarn;
                case 16:
                    return ScottPlot.Drawing.Colormap.Tempo;
                case 17:
                    return ScottPlot.Drawing.Colormap.Thermal;
                case 18:
                    return ScottPlot.Drawing.Colormap.Topo;
                case 19:
                    return ScottPlot.Drawing.Colormap.Turbid;
                case 20:
                    return ScottPlot.Drawing.Colormap.Turbo;
                case 21:
                    return ScottPlot.Drawing.Colormap.Diff;
                case 22:
                    return ScottPlot.Drawing.Colormap.Dense;
                case 23:
                    return ScottPlot.Drawing.Colormap.Delta;
                case 24:
                    return ScottPlot.Drawing.Colormap.Deep;
                case 25:
                    return ScottPlot.Drawing.Colormap.Curl;
                case 26:
                    return ScottPlot.Drawing.Colormap.Blues;
                case 27:
                    return ScottPlot.Drawing.Colormap.Balance;
                case 28:
                    return ScottPlot.Drawing.Colormap.Amp;
                case 29:
                    return ScottPlot.Drawing.Colormap.Algae;
                case 30:
                    return ScottPlot.Drawing.Colormap.Viridis;
                case 31:
                    return Scope_Persistence_Colormap;
                default:
                    return Scope_Persistence_Colormap;
            }
        }

        private void Spectrogram_Theme_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (FFT_Hitmap_Colorbar == null) return;
            Update_Palette();
            FFT_Hitmap_Colorbar.UpdateColormap(Spectrogram_Heatmap_Process_Config());
            Render_Pending = true;
        }

        //256-entry opaque ARGB lookup table for the selected theme, used to color the persistence grid
        private void Update_Palette()
        {
            var Colormap = Spectrogram_Heatmap_Process_Config();
            var Table = new int[256];
            for (int i = 0; i < 256; i++)
            {
                var (r, g, b) = Colormap.GetRGB((byte)i);
                Table[i] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
            }
            Palette_ARGB = Table;
        }
    }
}
