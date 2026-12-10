using MahApps.Metro.Controls;
using NX_StarWave.Signal_Processing;

namespace YT
{
    public partial class YT_Plotter : MetroWindow
    {
        // Scope-style averaging: one running buffer whatever the count (was N full records of X and Y)
        private readonly Waveform_Averager Waveform_Average = new Waveform_Averager();

        private void Initialize_Waveform_Averaging()
        {
        }
    }
}
