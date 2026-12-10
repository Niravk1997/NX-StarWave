using MahApps.Metro.Controls;
using System;
using System.Windows;

namespace YT
{
    public partial class YT_Plotter : MetroWindow
    {
        private bool Persistence_Waveform_Process_Ready = false;

        private int Recorded_DataPoints = 0;
        private double Recorded_Total_Time = 0;

        private double[] Persistence_1_Plot_X;
        private double[] Persistence_1_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_2_Plot = null;
        private double[] Persistence_2_Plot_X;
        private double[] Persistence_2_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_3_Plot = null;
        private double[] Persistence_3_Plot_X;
        private double[] Persistence_3_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_4_Plot = null;
        private double[] Persistence_4_Plot_X;
        private double[] Persistence_4_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_5_Plot = null;
        private double[] Persistence_5_Plot_X;
        private double[] Persistence_5_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_6_Plot = null;
        private double[] Persistence_6_Plot_X;
        private double[] Persistence_6_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_7_Plot = null;
        private double[] Persistence_7_Plot_X;
        private double[] Persistence_7_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_8_Plot = null;
        private double[] Persistence_8_Plot_X;
        private double[] Persistence_8_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_9_Plot = null;
        private double[] Persistence_9_Plot_X;
        private double[] Persistence_9_Plot_Y;

        private ScottPlot.Plottable.SignalPlotXY Persistence_10_Plot = null;
        private double[] Persistence_10_Plot_X;
        private double[] Persistence_10_Plot_Y;

        private void Enable_Persistence_Effect_Click(object sender, RoutedEventArgs e)
        {
            if (Persistence_Effect_IsEnabled)
            {
                Recorded_DataPoints = 0;
                Recorded_Total_Time = 0;
                Initialize_Intensities_Array(1);
                Initialize_Persistence_Waveforms(Persistence_Color);
                Persistence_Waveforms_Visible(Visible_Persistence_Waveforms);
                Persistence_Waveform_Process_Ready = true;
            }
            else
            {
                Persistence_Waveform_Process_Ready = false;
                Remove_Persistence_Waveforms();
                Null_Intensities_Array();
            }
        }

        private void Set_Initial_Persistence_Color(string Color)
        {
            Persistence_Color = Color;
        }

        private void Set_Persistence_Color()
        {
            System.Drawing.Color color = System.Drawing.ColorTranslator.FromHtml(Persistence_Color);
            if (Persistence_Color_SelectedType == 0)
            {
                Set_Persistence_WaveformColors(new double[] { 255, 255, 255, 255, 255, 255, 255, 255, 255 }, color);
            }
            else
            {
                Set_Persistence_WaveformColors(new double[] { 230, 205, 180, 155, 130, 105, 80, 55, 30 }, color);
            }
        }

        private void Set_Persistence_WaveformColors(double[] Alpha, System.Drawing.Color color)
        {
            if (Persistence_2_Plot != null)
            {
                Persistence_2_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[0], color);
            }
            if (Persistence_3_Plot != null)
            {
                Persistence_3_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[1], color);
            }
            if (Persistence_4_Plot != null)
            {
                Persistence_4_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[2], color);
            }
            if (Persistence_5_Plot != null)
            {
                Persistence_5_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[3], color);
            }
            if (Persistence_6_Plot != null)
            {
                Persistence_6_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[4], color);
            }
            if (Persistence_7_Plot != null)
            {
                Persistence_7_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[5], color);
            }
            if (Persistence_8_Plot != null)
            {
                Persistence_8_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[6], color);
            }
            if (Persistence_9_Plot != null)
            {
                Persistence_9_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[7], color);
            }
            if (Persistence_10_Plot != null)
            {
                Persistence_10_Plot.Color = System.Drawing.Color.FromArgb((int)Alpha[8], color);
            }
        }

        // Last 10 records, newest first ([0] is the live record). Moving a record down a level only moves references:
        // the old code copied all ten records (twenty arrays) on every acquisition. Records over 1M points keep their
        // min/max envelope (8k points) instead of a full copy, so ten of them don't hold gigabytes.
        private readonly (double[] X, double[] Y, int Count)[] Persistence_Layers = new (double[] X, double[] Y, int Count)[10];

        private void Process_Persistence_Waveform_Data()
        {
            if (Data_Points != Recorded_DataPoints || Total_Time != Recorded_Total_Time)
            {
                Recorded_DataPoints = Data_Points;
                Recorded_Total_Time = Total_Time;
                Array.Clear(Persistence_Layers);
            }
            var recycled = Persistence_Layers[^1];
            for (int i = Persistence_Layers.Length - 1; i > 0; i--) Persistence_Layers[i] = Persistence_Layers[i - 1];

            int n = Math.Min(Data_Points, Math.Min(X_Waveform_Values.Length, Y_Waveform_Values.Length));
            if (n <= Graph_Shared.Spectrum_View.Direct_Limit)
            {
                double[] x = recycled.X != null && recycled.X.Length == n ? recycled.X : new double[n];
                double[] y = recycled.Y != null && recycled.Y.Length == n ? recycled.Y : new double[n];
                Array.Copy(X_Waveform_Values, x, n);
                Array.Copy(Y_Waveform_Values, y, n);
                Persistence_Layers[0] = (x, y, n);
            }
            else
            {
                var (x, y) = Graph_Shared.Waveform_View.Snapshot(X_Waveform_Values, Y_Waveform_Values, n);
                Persistence_Layers[0] = (x, y, x.Length);
            }
        }

        public void Initialize_Intensities_Array(int N_Samples)
        {
            Array.Clear(Persistence_Layers);
            Persistence_1_Plot_X = new double[N_Samples]; Persistence_1_Plot_Y = new double[N_Samples];
            Persistence_2_Plot_X = new double[N_Samples]; Persistence_2_Plot_Y = new double[N_Samples];
            Persistence_3_Plot_X = new double[N_Samples]; Persistence_3_Plot_Y = new double[N_Samples];
            Persistence_4_Plot_X = new double[N_Samples]; Persistence_4_Plot_Y = new double[N_Samples];
            Persistence_5_Plot_X = new double[N_Samples]; Persistence_5_Plot_Y = new double[N_Samples];
            Persistence_6_Plot_X = new double[N_Samples]; Persistence_6_Plot_Y = new double[N_Samples];
            Persistence_7_Plot_X = new double[N_Samples]; Persistence_7_Plot_Y = new double[N_Samples];
            Persistence_8_Plot_X = new double[N_Samples]; Persistence_8_Plot_Y = new double[N_Samples];
            Persistence_9_Plot_X = new double[N_Samples]; Persistence_9_Plot_Y = new double[N_Samples];
            Persistence_10_Plot_X = new double[N_Samples]; Persistence_10_Plot_Y = new double[N_Samples];
        }

        public void Null_Intensities_Array()
        {
            Array.Clear(Persistence_Layers);
            Persistence_1_Plot_X = null;
            Persistence_1_Plot_Y = null;

            Persistence_2_Plot_X = null;
            Persistence_2_Plot_Y = null;

            Persistence_3_Plot_X = null;
            Persistence_3_Plot_Y = null;

            Persistence_4_Plot_X = null;
            Persistence_4_Plot_Y = null;

            Persistence_5_Plot_X = null;
            Persistence_5_Plot_Y = null;

            Persistence_6_Plot_X = null;
            Persistence_6_Plot_Y = null;

            Persistence_7_Plot_X = null;
            Persistence_7_Plot_Y = null;

            Persistence_8_Plot_X = null;
            Persistence_8_Plot_Y = null;

            Persistence_9_Plot_X = null;
            Persistence_9_Plot_Y = null;

            Persistence_10_Plot_X = null;
            Persistence_10_Plot_Y = null;
        }

        private void Initialize_Persistence_Waveforms(string Color)
        {
            Persistence_2_Plot = Graph.Plot.AddSignalXY(Persistence_2_Plot_X, Persistence_2_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_2_Plot.MarkerSize = 1;
            Persistence_2_Plot.MaxRenderIndex = 0;
            Persistence_2_Plot.IsVisible = false;
            Persistence_3_Plot = Graph.Plot.AddSignalXY(Persistence_3_Plot_X, Persistence_3_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_3_Plot.MarkerSize = 1;
            Persistence_3_Plot.MaxRenderIndex = 0;
            Persistence_3_Plot.IsVisible = false;
            Persistence_4_Plot = Graph.Plot.AddSignalXY(Persistence_4_Plot_X, Persistence_4_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_4_Plot.MarkerSize = 1;
            Persistence_4_Plot.MaxRenderIndex = 0;
            Persistence_4_Plot.IsVisible = false;
            Persistence_5_Plot = Graph.Plot.AddSignalXY(Persistence_5_Plot_X, Persistence_5_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_5_Plot.MarkerSize = 1;
            Persistence_5_Plot.MaxRenderIndex = 0;
            Persistence_5_Plot.IsVisible = false;
            Persistence_6_Plot = Graph.Plot.AddSignalXY(Persistence_6_Plot_X, Persistence_6_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_6_Plot.MarkerSize = 1;
            Persistence_6_Plot.MaxRenderIndex = 0;
            Persistence_6_Plot.IsVisible = false;
            Persistence_7_Plot = Graph.Plot.AddSignalXY(Persistence_7_Plot_X, Persistence_7_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_7_Plot.MarkerSize = 1;
            Persistence_7_Plot.MaxRenderIndex = 0;
            Persistence_7_Plot.IsVisible = false;
            Persistence_8_Plot = Graph.Plot.AddSignalXY(Persistence_8_Plot_X, Persistence_8_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_8_Plot.MarkerSize = 1;
            Persistence_8_Plot.MaxRenderIndex = 0;
            Persistence_8_Plot.IsVisible = false;
            Persistence_9_Plot = Graph.Plot.AddSignalXY(Persistence_9_Plot_X, Persistence_9_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_9_Plot.MarkerSize = 1;
            Persistence_9_Plot.MaxRenderIndex = 0;
            Persistence_9_Plot.IsVisible = false;
            Persistence_10_Plot = Graph.Plot.AddSignalXY(Persistence_10_Plot_X, Persistence_10_Plot_Y, color: System.Drawing.ColorTranslator.FromHtml(Color), label: null);
            Persistence_10_Plot.MarkerSize = 1;
            Persistence_10_Plot.MaxRenderIndex = 0;
            Persistence_10_Plot.IsVisible = false;
        }

        private void Update_Visible_Persistence_Waveforms()
        {
            var plots = new[] { Persistence_2_Plot, Persistence_3_Plot, Persistence_4_Plot, Persistence_5_Plot, Persistence_6_Plot,
                Persistence_7_Plot, Persistence_8_Plot, Persistence_9_Plot, Persistence_10_Plot };
            var live = Persistence_Layers[0];
            for (int k = 0; k < plots.Length; k++)
            {
                var plot = plots[k];
                if (plot == null || k + 2 > Visible_Persistence_Waveforms) continue;
                var layer = Persistence_Layers[k + 1];
                if (layer.X == null) layer = live; // not filled yet: hidden under the live trace
                if (layer.X == null) continue;
                plot.MaxRenderIndex = 0;
                plot.Xs = layer.X;
                plot.Ys = layer.Y;
                plot.MaxRenderIndex = Math.Max(0, layer.Count - 1);
            }
        }

        private void Remove_Persistence_Waveforms()
        {
            Graph.Plot.Remove(plottable: Persistence_2_Plot);
            Graph.Plot.Remove(plottable: Persistence_3_Plot);
            Graph.Plot.Remove(plottable: Persistence_4_Plot);
            Graph.Plot.Remove(plottable: Persistence_5_Plot);
            Graph.Plot.Remove(plottable: Persistence_6_Plot);
            Graph.Plot.Remove(plottable: Persistence_7_Plot);
            Graph.Plot.Remove(plottable: Persistence_8_Plot);
            Graph.Plot.Remove(plottable: Persistence_9_Plot);
            Graph.Plot.Remove(plottable: Persistence_10_Plot);
        }

        private void Persistence_Waveforms_Visible(int Select)
        {
            if (Select >= 2)
            {
                if (Persistence_2_Plot != null)
                {
                    Persistence_2_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_2_Plot != null)
                {
                    Persistence_2_Plot.IsVisible = false;
                }
            }
            if (Select >= 3)
            {
                if (Persistence_3_Plot != null)
                {
                    Persistence_3_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_3_Plot != null)
                {
                    Persistence_3_Plot.IsVisible = false;
                }
            }
            if (Select >= 4)
            {
                if (Persistence_4_Plot != null)
                {
                    Persistence_4_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_4_Plot != null)
                {
                    Persistence_4_Plot.IsVisible = false;
                }
            }
            if (Select >= 5)
            {
                if (Persistence_5_Plot != null)
                {
                    Persistence_5_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_5_Plot != null)
                {
                    Persistence_5_Plot.IsVisible = false;
                }
            }
            if (Select >= 6)
            {
                if (Persistence_6_Plot != null)
                {
                    Persistence_6_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_6_Plot != null)
                {
                    Persistence_6_Plot.IsVisible = false;
                }
            }
            if (Select >= 7)
            {
                if (Persistence_7_Plot != null)
                {
                    Persistence_7_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_7_Plot != null)
                {
                    Persistence_7_Plot.IsVisible = false;
                }
            }
            if (Select >= 8)
            {
                if (Persistence_8_Plot != null)
                {
                    Persistence_8_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_8_Plot != null)
                {
                    Persistence_8_Plot.IsVisible = false;
                }
            }
            if (Select >= 9)
            {
                if (Persistence_9_Plot != null)
                {
                    Persistence_9_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_9_Plot != null)
                {
                    Persistence_9_Plot.IsVisible = false;
                }
            }
            if (Select >= 10)
            {
                if (Persistence_10_Plot != null)
                {
                    Persistence_10_Plot.IsVisible = true;
                }
            }
            else
            {
                if (Persistence_10_Plot != null)
                {
                    Persistence_10_Plot.IsVisible = false;
                }
            }
        }
    }
}
