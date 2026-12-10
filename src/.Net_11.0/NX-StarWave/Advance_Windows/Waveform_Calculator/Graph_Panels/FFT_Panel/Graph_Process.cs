using System;
using System.Windows.Controls;

namespace FFT_Panel
{
    public partial class FFT_Panel : UserControl
    {
        private ScottPlot.Plottable.SignalPlotXY Expression_FFT;
        private ScottPlot.Plottable.SignalPlotXY Expression_Phase;

        // Draws the spectrum (decimated for the visible range above 1M bins)
        private Graph_Shared.Spectrum_View FFT_View;

        private void FFT_Plot_Initialize()
        {
            if (ControlzEx.Theming.ThemeManager.Current.DetectTheme().BaseColorScheme.Equals("Dark"))
            {
                Graph.Plot.Style(ScottPlot.Style.Black);
                Graph.Plot.YAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
                Graph.Plot.XAxis.Color(color: System.Drawing.ColorTranslator.FromHtml("#FFFFFFFF"));
            }
            Graph.Plot.XAxis.TickLabelFormat(Axis_Scale_Config.X_Axis_Time_SI_Prefix_Scale); //X Axis
            Graph.Plot.YAxis.TickLabelFormat(Axis_Scale_Config.Y_Axis_SI_Prefix_Scale); //Y Axis
            Expression_FFT = Graph.Plot.AddSignalXY(Frequency, Magnitude, System.Drawing.ColorTranslator.FromHtml(FFT_Color), FFT_Title);
            Expression_FFT.MaxRenderIndex = 0;
            Graph.Plot.Title(FFT_Title);
            Graph.Plot.XAxis.Label("Frequency (Hz)");
            Axis_Scale_Config.X_Axis_Units = "Hz";
            if (FFT_Units_dB)
            {
                Graph.Plot.YAxis.Label("Magitude (dB) " + Y_Axis_Title);
                Axis_Scale_Config.Y_Axis_Units = "dB";
            }
            else
            {
                Graph.Plot.YAxis.Label("Magitude " + Y_Axis_Title);
                Axis_Scale_Config.Y_Axis_Units = Y_Axis_units;
            }
            if (Show_Phase)
            {
                Expression_Phase = Graph.Plot.AddSignalXY(Frequency, Phase, System.Drawing.ColorTranslator.FromHtml("#D95319"), "Phase");
                Expression_Phase.YAxisIndex = 1;
                Graph.Plot.YAxis2.Ticks(true);
                Expression_Phase.IsVisible = true;
                if (Phase_Units_Degree)
                {
                    Graph.Plot.YAxis2.Label("Phase (Degrees)");
                }
                else
                {
                    Graph.Plot.YAxis2.Label("Phase (Radians)");
                }
            }
            FFT_View = new Graph_Shared.Spectrum_View(Graph, Expression_FFT, Expression_Phase);
            Initialize_Error_Annotation();
            Graph.Refresh();
        }

        private void Plot_FFT_Data()
        {
            try
            {
                FFT_View.Show(Frequency, Magnitude, Show_Phase ? Phase : null, AutoAxis_MenuItem.IsChecked == true);
                if (AutoAxis_MenuItem.IsChecked == true)
                {
                    Graph.Plot.AxisAuto();
                }
                Graph.Refresh();
            }
            catch (Exception)
            {

            }
        }
    }
}
