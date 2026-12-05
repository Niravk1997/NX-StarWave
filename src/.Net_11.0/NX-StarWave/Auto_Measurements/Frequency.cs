namespace Auto_Measurements
{
    public partial class Automatic_Measurements
    {
        /// <summary>1 / average period (see Period). Returns 0 when there are fewer than two edges, as before.</summary>
        internal double Frequency(double[] X_Waveform_Values, double[] Y_Waveform_Values, int Data_Points, double Waveform_Max, double Waveform_Min)
        {
            double f = new Waveform_Analyzer(X_Waveform_Values, Y_Waveform_Values, Data_Points, Settings).Frequency;
            return double.IsNaN(f) ? 0 : f;
        }

        internal double Frequency(double Period)
        {
            return Period == 0 || double.IsNaN(Period) ? 0 : 1 / Period;
        }
    }
}
