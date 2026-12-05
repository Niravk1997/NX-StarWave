namespace Auto_Measurements
{
    public partial class Automatic_Measurements
    {
        /// <summary>Reference levels, hysteresis and Top/Base method used by Period and Frequency.</summary>
        public Measurement_Settings Settings { get; set; } = new Measurement_Settings();

        /// <summary>
        /// Average period between mid-level edges, with hysteresis and interpolated crossing times (see Waveform_Analyzer).
        /// Returns 0 when there are fewer than two edges, as before. Waveform_Max/Min are kept for compatibility; the
        /// mid level now comes from Top/Base so a single noise spike can't move it.
        /// </summary>
        internal double Period(double[] X_Waveform_Values, double[] Y_Waveform_Values, int Data_Points, double Waveform_Max, double Waveform_Min)
        {
            double p = new Waveform_Analyzer(X_Waveform_Values, Y_Waveform_Values, Data_Points, Settings).Period;
            return double.IsNaN(p) ? 0 : p;
        }

        internal double Period(double Frequency)
        {
            return Frequency == 0 || double.IsNaN(Frequency) ? 0 : 1 / Frequency;
        }
    }
}
