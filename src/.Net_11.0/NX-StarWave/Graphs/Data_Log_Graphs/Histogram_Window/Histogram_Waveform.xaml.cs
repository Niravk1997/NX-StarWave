using MahApps.Metro.Controls;
using MathNet.Numerics.Statistics;
using System;
using System.Linq;

namespace Channel_DataLogger
{
    /// <summary>
    /// Interaction logic for Histogram_Waveform.xaml
    /// </summary>
    public partial class Histogram_Waveform : MetroWindow
    {
        private double[] Measurement_Data;

        private int Measurement_Count;

        //determines the maximum and minimum histogram value, calculated from Measurement_Data array
        private double maxValue;
        private NX_StarWave.Signal_Processing.Waveform_Statistics Summary;
        private double minValue;

        public Histogram_Waveform(string Graph_Owner, string Window_Title, int Start_Sample, int End_Sample, string Graph_Title, string X_Axis_Label, int Red, int Green, int Blue, double[] Measurement_Data, int Measurement_Count, int Buckets, double BarWidth, float BarBorder, bool Curve)
        {
            InitializeComponent();
            Graph_RightClick_Menu();
            DataContext = this;
            this.Title = Graph_Owner + " " + Window_Title;
            this.Measurement_Data = Measurement_Data;
            this.Measurement_Count = Measurement_Count;
            // One pass for the summary values (was a pass each, plus two LINQ counts)
            Summary = NX_StarWave.Signal_Processing.Waveform_Statistics.Compute(this.Measurement_Data, 0, this.Measurement_Data.Length);
            maxValue = Summary.Max;
            minValue = Summary.Min;
            Graph.Plot.Title(Graph_Title);

            Add_Histogram(X_Axis_Label, Buckets, Red, Green, Blue, BarWidth, BarBorder, Curve, Measurement_Count, maxValue, minValue);

            Start_Sample_Label.Content = Start_Sample;
            End_Sample_Label.Content = End_Sample;
            Buckets_Label.Content = Buckets;
        }

        private void Add_Histogram(string X_Axis_Label, int Buckets, int Red, int Green, int Blue, double BarWidth, float BarBorder, bool Curve, int Measurement_Count, double maxValue, double minValue)
        {
            try
            {
                // Exact counts in one pass (same buckets as before)
                var Histogram_Data = new NX_StarWave.Signal_Processing.Waveform_Histogram();
                Histogram_Data.Compute(Measurement_Data, Measurement_Data.Length, Buckets);
                double[] values = Histogram_Data.Counts;
                double[] positions = Histogram_Data.Lower_Bounds;

                ScottPlot.Plottable.BarPlot Histogram = Graph.Plot.AddBar(values, positions, color: System.Drawing.Color.FromArgb(Red, Green, Blue));

                if (double.IsInfinity(Histogram_Data.Width / 2) || double.IsNaN(Histogram_Data.Width / 2))
                {
                    Histogram.PositionOffset = 0;
                }
                else
                {
                    Histogram.PositionOffset = Histogram_Data.Width / 2;
                }

                Histogram.BarWidth = Histogram_Data.Width;

                if (BarWidth == 0)
                {
                    Histogram.BarWidth = Histogram_Data.Width;
                }
                else
                {
                    Histogram.BarWidth = BarWidth;
                }

                Histogram.BorderLineWidth = BarBorder;

                if (Curve == true)
                {
                    Graph.Plot.AddScatterLines(xs: positions, ys: values, color: System.Drawing.Color.Black, lineWidth: BarBorder, lineStyle: ScottPlot.LineStyle.Solid);
                }

                Total_Samples_Label.Content = this.Measurement_Count;
                int Positive = 0, Negative = 0;
                foreach (double v in this.Measurement_Data) { if (v >= 0) Positive++; else if (v < 0) Negative++; }
                Positive_Samples_Label.Content = Positive;
                Negative_Samples_Label.Content = Negative;
                Sample_Average_Label.Content = double.IsNaN(Summary.Mean) ? 0 : (decimal)Math.Round(Summary.Mean, 6);
                Max_Recorded_Sample_Label.Content = (decimal)maxValue;
                Min_Recorded_Sample_Label.Content = (decimal)minValue;
                if (ControlzEx.Theming.ThemeManager.Current.DetectTheme().BaseColorScheme.Equals("Dark"))
                {
                    Graph.Plot.Style(ScottPlot.Style.Black);
                    Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                    Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                }
                Graph.Plot.YAxis.Label("Count (#)");
                Graph.Plot.XAxis.Label(X_Axis_Label);
                Graph.Plot.SetAxisLimits(yMin: 0);
                Graph.Render();
            }
            catch (Exception Ex)
            {
                Graph.Plot.AddAnnotation(Ex.Message, -10, -10);
                Graph.Plot.AddText("Failed to create an Histogram, try again.", 5, 0, size: 20, color: System.Drawing.Color.Red);
                Graph.Plot.AxisAuto();
                Graph.Render();
            }
        }
    }
}
