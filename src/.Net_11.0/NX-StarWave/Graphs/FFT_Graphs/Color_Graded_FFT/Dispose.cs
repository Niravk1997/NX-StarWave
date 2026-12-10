using MahApps.Metro.Controls;
using System;

namespace Color_Graded_FFT
{
    public partial class Color_Graded_FFT_Plotter : MetroWindow
    {
        private void Window_Closed(object sender, EventArgs e)
        {
            try
            {
                Waveform_Data_Queue.Dispose();
                Waveform_Data_Process.Dispose();
                Spectrum.Release();
                Graph.Plot.Clear();
                Waveform_Data_Process = null;
                Waveform_Data_Queue = null;
                Magnitude = null;
                Frequency = null;
                FFT_Hitmap?.Dispose_Bitmap();
                FFT_Hitmap = null;
                FFT_Hitmap_Pixels = null;
                FFT_Hitmap_Colorbar = null;
                Live_Trace = null;
                Persistence_Clock.Stop();
                this.Close();
            }
            catch (Exception)
            {

            }
        }
    }
}
