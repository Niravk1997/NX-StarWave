namespace Interpolations
{
    public partial class Waveform_Interpolations
    {
        //--------------------------------------------------------------------------
        // Sin(x)/x interpolation, as on an oscilloscope: band-limited reconstruction with a windowed-sinc
        // FIR filter (see NX_StarWave.Signal_Processing.Sinc_Resampler). Original samples are kept exactly.
        private (double[], double[]) Sinc_Interpolation(double[] X, double[] Y, int Resampling_Factor, double Start_Time, double Stop_Time, int Original_Data_Points)
        {
            int Resample_Data_Length = Original_Data_Points * Resampling_Factor;
            double[] New_X = Resample_Grid(X, Resampling_Factor, Original_Data_Points);
            double[] New_Y = new double[Resample_Data_Length];
            NX_StarWave.Signal_Processing.Sinc_Resampler.Resample(new System.ReadOnlySpan<double>(Y, 0, Original_Data_Points), Resampling_Factor, New_Y);
            return (New_X, New_Y);
        }
        //--------------------------------------------------------------------------
    }
}
