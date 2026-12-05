namespace Interpolations
{
    public partial class Waveform_Interpolations
    {
        internal int Interpolation_Type { get; set; }

        public Waveform_Interpolations(int Interpolation_Type)
        {
            this.Interpolation_Type = Interpolation_Type;
        }

        internal (double[], double[]) Interpolation_Results(double[] X, double[] Y, int Resampling_Factor, double Start_Time, double Stop_Time, int Original_Data_Points)
        {
            switch (Interpolation_Type)
            {
                case 0:
                    return LinearSpline_Interpolation(X, Y, Resampling_Factor, Start_Time, Stop_Time, Original_Data_Points);
                case 1:
                    return CubicSpline_Interpolation(X, Y, Resampling_Factor, Start_Time, Stop_Time, Original_Data_Points);
                case 2:
                    return Sinc_Interpolation(X, Y, Resampling_Factor, Start_Time, Stop_Time, Original_Data_Points);
                default:
                    return (null, null);
            }
        }

        /// <summary>
        /// Output positions for all interpolation types: X[0] + k * dx / factor, k &lt; N * factor.
        /// Every original sample falls exactly on the grid (k = i * factor). The previous grid,
        /// Linspace(Start_Time, Stop_Time, N * factor), did not, and for time-domain waveforms ran one
        /// sample past the end of the record.
        /// </summary>
        private double[] Resample_Grid(double[] X, int Resampling_Factor, int Original_Data_Points)
        {
            int Length = Original_Data_Points * Resampling_Factor;
            double[] Grid = new double[Length];
            double Step = Original_Data_Points > 1 ? (X[Original_Data_Points - 1] - X[0]) / (Original_Data_Points - 1) / Resampling_Factor : 0;
            for (int k = 0; k < Length; k++)
            {
                Grid[k] = X[0] + k * Step;
            }
            return Grid;
        }
    }
}
