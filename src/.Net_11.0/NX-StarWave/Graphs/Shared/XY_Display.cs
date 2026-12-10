namespace Graph_Shared
{
    /// <summary>
    /// Pairs two channels for an XY (Lissajous) plot. Records of any length work: both channels are cut to the shorter
    /// one (a scatter needs equal lengths), and records over Max_Points are shown as every k-th sample pair, so a
    /// 100M-point record draws as fast as a short one. Every point drawn is a real (x, y) sample. The XY windows used to
    /// refuse records over 2,001 points (and then drew five zeros).
    /// </summary>
    public static class XY_Display
    {
        public const int Max_Points = 1 << 18;

        /// <summary>Returns equal-length arrays to draw and the sample step used (1 = every sample).</summary>
        public static (double[] x, double[] y, int step) Build(double[] a, int a_Count, double[] b, int b_Count)
        {
            if (a == null || b == null) return (new double[1], new double[1], 1);
            int n = System.Math.Min(System.Math.Min(a_Count, a.Length), System.Math.Min(b_Count, b.Length));
            if (n < 1) return (new double[1], new double[1], 1);
            if (n <= Max_Points && a.Length == n && b.Length == n) return (a, b, 1); // shared read-only, no copy
            int step = (n + Max_Points - 1) / Max_Points;
            int m = (n + step - 1) / step;
            var x = new double[m];
            var y = new double[m];
            for (int i = 0, k = 0; k < m; i += step, k++)
            {
                x[k] = a[i];
                y[k] = b[i];
            }
            return (x, y, step);
        }
    }
}
