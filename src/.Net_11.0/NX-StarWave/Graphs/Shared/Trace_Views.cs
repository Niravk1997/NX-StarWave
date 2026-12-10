using NX_StarWave.Signal_Processing;
using ScottPlot.Plottable;
using System;

namespace Graph_Shared
{
    /// <summary>
    /// Puts a spectrum on a ScottPlot graph. Up to Direct_Limit bins the arrays are drawn as they are (as before).
    /// Longer spectra (up to 250M bins for a 500M-point FFT) are drawn like a scope draws a long record: the highest
    /// bin of each of 4096 groups across the visible frequency range, recomputed whenever the graph is zoomed or
    /// panned. Peaks, markers and the gated tables still use the full-resolution arrays. UI thread only.
    /// </summary>
    public sealed class Spectrum_View
    {
        /// <summary>Spectra up to this many bins are drawn without decimation.</summary>
        public const int Direct_Limit = 1 << 20;

        /// <summary>Display interpolation (spline / sin(x)/x) is skipped above this many bins: it would multiply gigabytes.</summary>
        public const int Interpolation_Limit = 1 << 20;

        private const int Groups = 4096;

        private readonly ScottPlot.WpfPlot Graph;
        private readonly SignalPlotXY Magnitude_Plot, Phase_Plot;
        private readonly bool Follow_Zoom;
        private readonly int[] Index = new int[2 * Groups + 2];
        private readonly double[] X = new double[2 * Groups + 2], Y = new double[2 * Groups + 2], P = new double[2 * Groups + 2];
        private double[] Full_Frequency, Full_Magnitude, Full_Phase;
        private int Full_Count;
        private bool Updating;

        /// <summary>True while the graph shows a decimated copy.</summary>
        public bool Is_Decimated { get; private set; }

        public Spectrum_View(ScottPlot.WpfPlot graph, SignalPlotXY magnitude, SignalPlotXY phase = null, bool follow_Zoom = true)
        {
            Graph = graph;
            Magnitude_Plot = magnitude;
            Phase_Plot = phase;
            Follow_Zoom = follow_Zoom;
            if (follow_Zoom) Graph.AxesChanged += On_Axes_Changed;
        }

        /// <summary>
        /// Shows a spectrum. whole_Range: decimate across every bin (the axes are about to be auto-scaled);
        /// otherwise across the current X limits. phase may be null.
        /// </summary>
        public void Show(double[] frequency, double[] magnitude, double[] phase, bool whole_Range)
        {
            if (frequency == null || magnitude == null) return;
            int count = Math.Min(frequency.Length, magnitude.Length);
            if (phase != null) count = Math.Min(count, phase.Length);
            if (count < 1) return;
            Full_Frequency = frequency;
            Full_Magnitude = magnitude;
            Full_Phase = phase;
            Full_Count = count;

            if (count <= Direct_Limit)
            {
                Is_Decimated = false;
                Set(Magnitude_Plot, frequency, magnitude, count);
                if (Phase_Plot != null && phase != null) Set(Phase_Plot, frequency, phase, count);
                return;
            }
            Is_Decimated = true;
            if (whole_Range || !Follow_Zoom) Decimate(double.NaN, double.NaN);
            else
            {
                var limits = Graph.Plot.GetAxisLimits();
                Decimate(limits.XMin, limits.XMax);
            }
        }

        /// <summary>Drops the references to the full arrays (window closing).</summary>
        public void Release()
        {
            Full_Frequency = Full_Magnitude = Full_Phase = null;
            Full_Count = 0;
            if (Follow_Zoom) Graph.AxesChanged -= On_Axes_Changed;
        }

        private void Decimate(double x_Min, double x_Max)
        {
            var (first, last) = Spectrum_Display.Visible_Range(Full_Frequency, Full_Count, x_Min, x_Max);
            int n = Spectrum_Display.Peak_Indices(Full_Magnitude, first, last, Groups, Index);
            if (n < 1) return;
            bool phase = Full_Phase != null && Phase_Plot != null;
            for (int i = 0; i < n; i++)
            {
                int k = Index[i];
                X[i] = Full_Frequency[k];
                Y[i] = Full_Magnitude[k];
                if (phase) P[i] = Full_Phase[k];
            }
            // Unused tail: repeat the last point (X must stay ascending)
            for (int i = n; i < X.Length; i++) { X[i] = X[n - 1]; Y[i] = Y[n - 1]; P[i] = P[n - 1]; }
            Set(Magnitude_Plot, X, Y, n);
            if (phase) Set(Phase_Plot, X, P, n);
        }

        private static void Set(SignalPlotXY plot, double[] x, double[] y, int count)
        {
            plot.MaxRenderIndex = 0;
            plot.Xs = x;
            plot.Ys = y;
            plot.MaxRenderIndex = Math.Max(0, count - 1);
        }

        private void On_Axes_Changed(object sender, EventArgs e)
        {
            if (!Is_Decimated || Updating || Full_Frequency == null) return;
            Updating = true;
            try
            {
                var limits = Graph.Plot.GetAxisLimits();
                Decimate(limits.XMin, limits.XMax);
                Graph.Refresh();
            }
            catch (Exception) { }
            finally { Updating = false; }
        }
    }

    /// <summary>
    /// Same for a time waveform: up to Direct_Limit samples drawn as they are, longer records (500M samples) as the
    /// min/max envelope of 4096 groups across the visible time range. Can show the record multiplied by the FFT
    /// window (zero outside the samples the FFT used). UI thread only.
    /// </summary>
    public sealed class Waveform_View
    {
        private const int Groups = 4096;

        private readonly ScottPlot.WpfPlot Graph;
        private readonly SignalPlotXY Plot;
        private readonly double[] X = new double[2 * Groups + 2], Y = new double[2 * Groups + 2];
        private double[] Full_X, Full_Y;
        private int Full_Count;
        private Window_Shape Window;
        private int Window_First;
        private bool Updating;

        public bool Is_Decimated { get; private set; }

        private readonly bool Follow_Zoom;

        public Waveform_View(ScottPlot.WpfPlot graph, SignalPlotXY plot, bool follow_Zoom = true)
        {
            Graph = graph;
            Plot = plot;
            Follow_Zoom = follow_Zoom;
            if (follow_Zoom) Graph.AxesChanged += On_Axes_Changed;
        }

        /// <summary>Shows x/y (count points); with a window, y times the window from window_First on.</summary>
        public void Show(double[] x, double[] y, int count, bool whole_Range, Window_Shape window = null, int window_First = 0)
        {
            if (x == null || y == null) return;
            count = Math.Min(count, Math.Min(x.Length, y.Length));
            if (count < 1) return;
            Full_X = x; Full_Y = y; Full_Count = count;
            Window = window != null && window.Is_Rectangular ? null : window;
            Window_First = window_First;
            if (count <= Spectrum_View.Direct_Limit && Window == null)
            {
                Is_Decimated = false;
                Plot.MaxRenderIndex = 0;
                Plot.Xs = x;
                Plot.Ys = y;
                Plot.MaxRenderIndex = count - 1;
                return;
            }
            Is_Decimated = true;
            if (whole_Range || !Follow_Zoom) Decimate(double.NaN, double.NaN);
            else
            {
                var limits = Graph.Plot.GetAxisLimits();
                Decimate(limits.XMin, limits.XMax);
            }
        }

        /// <summary>Envelope of the whole record into new arrays (for persistence layers that outlive the record).</summary>
        public static (double[] x, double[] y) Snapshot(double[] x, double[] y, int count)
        {
            count = Math.Min(count, Math.Min(x.Length, y.Length));
            var ox = new double[2 * Groups + 2];
            var oy = new double[2 * Groups + 2];
            int n = Spectrum_Display.Envelope(x, y, 0, count - 1, Groups, ox, oy);
            Array.Resize(ref ox, n);
            Array.Resize(ref oy, n);
            return (ox, oy);
        }

        public void Release()
        {
            Full_X = Full_Y = null;
            Window = null;
            if (Follow_Zoom) Graph.AxesChanged -= On_Axes_Changed;
        }

        private void Decimate(double x_Min, double x_Max)
        {
            var (first, last) = Spectrum_Display.Visible_Range(Full_X, Full_Count, x_Min, x_Max);
            int n = Spectrum_Display.Envelope(Full_X, Full_Y, first, last, Groups, X, Y, Window, Window_First);
            if (n < 1) return;
            for (int i = n; i < X.Length; i++) { X[i] = X[n - 1]; Y[i] = Y[n - 1]; }
            Plot.MaxRenderIndex = 0;
            Plot.Xs = X;
            Plot.Ys = Y;
            Plot.MaxRenderIndex = n - 1;
        }

        private void On_Axes_Changed(object sender, EventArgs e)
        {
            if (!Is_Decimated || Updating || Full_X == null) return;
            Updating = true;
            try
            {
                var limits = Graph.Plot.GetAxisLimits();
                Decimate(limits.XMin, limits.XMax);
                Graph.Refresh();
            }
            catch (Exception) { }
            finally { Updating = false; }
        }
    }
}
