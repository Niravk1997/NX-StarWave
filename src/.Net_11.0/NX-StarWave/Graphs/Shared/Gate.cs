using NX_StarWave.Signal_Processing;

namespace Graph_Shared
{
    /// <summary>Gate markers to sample indices.</summary>
    public static class Gate
    {
        /// <summary>
        /// First index with x >= start, and the index before the first x >= stop (the rule the gated tables have
        /// always used), by binary search on the ascending time / frequency axis instead of a scan from sample 0.
        /// </summary>
        public static (bool start_Found, bool stop_Found, int first, int last) Find(double[] x, int count, double start, double stop)
        {
            if (x == null) return (false, false, 0, 0);
            count = System.Math.Min(count, x.Length);
            if (count <= 0) return (false, false, 0, 0);
            int first = Spectrum_Display.Lower_Bound(x, count, start);
            int at_Stop = Spectrum_Display.Lower_Bound(x, count, stop);
            bool start_Found = first < count;
            bool stop_Found = at_Stop < count;
            return (start_Found, stop_Found, first, at_Stop - 1);
        }
    }
}
