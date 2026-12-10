using MahApps.Metro.Controls;
using System;

namespace FFT
{
    public partial class FFT_Plotter : MetroWindow
    {
        private void Window_Closed(object sender, EventArgs e)
        {
            try
            {
                Waveform_Data_Queue.Dispose();
                Waveform_Data_Process.Dispose();
                FFT_View?.Release();
                Spectrum.Release();
                Graph.Plot.Clear();
                FFT_Waveform = null;
                Waveform_Data_Process = null;
                Waveform_Data_Queue = null;
                Phase_Waveform = null;
                Magnitude = null;
                Frequency = null;
                Phase = null;
                this.Close();
            }
            catch (Exception)
            {

            }
        }
    }
}
