using System;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// "Temperature" palette used by oscilloscope and real-time spectrum analyzer persistence displays:
    /// rarely hit cells are cool (blue), frequently hit cells are hot (red), the very busiest turn white.
    /// </summary>
    public static class Persistence_Palette
    {
        //(position 0..1, R, G, B)
        private static readonly (double At, byte R, byte G, byte B)[] Stops =
        {
            (0.00,   0,  20, 160),
            (0.18,   0,  90, 255),
            (0.36,   0, 220, 230),
            (0.52,   0, 230,  60),
            (0.68, 240, 240,   0),
            (0.82, 255, 130,   0),
            (0.94, 255,  20,   0),
            (1.00, 255, 255, 255),
        };

        private static readonly (byte R, byte G, byte B)[] Table = Build_Table();

        private static (byte, byte, byte)[] Build_Table()
        {
            var table = new (byte, byte, byte)[256];
            for (int i = 0; i < 256; i++)
            {
                double t = i / 255.0;
                int s = 0;
                while (s < Stops.Length - 2 && t > Stops[s + 1].At) s++;
                var a = Stops[s];
                var b = Stops[s + 1];
                double f = Math.Clamp((t - a.At) / (b.At - a.At), 0, 1);
                table[i] = ((byte)Math.Round(a.R + (b.R - a.R) * f),
                            (byte)Math.Round(a.G + (b.G - a.G) * f),
                            (byte)Math.Round(a.B + (b.B - a.B) * f));
            }
            return table;
        }

        public static (byte R, byte G, byte B) Color_At(byte value) => Table[value];

        public static (byte R, byte G, byte B) Color_At(double fraction) =>
            Table[(int)Math.Round(Math.Clamp(fraction, 0, 1) * 255)];
    }
}
