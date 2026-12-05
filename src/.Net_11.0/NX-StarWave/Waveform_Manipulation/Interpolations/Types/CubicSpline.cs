using MathNet.Numerics.Interpolation;

namespace Interpolations
{
    public partial class Waveform_Interpolations
    {
        private (double[], double[]) CubicSpline_Interpolation(double[] X, double[] Y, int Resampling_Factor, double Start_Time, double Stop_Time, int Original_Data_Points)
        {
            int Resample_Data_Length = (Original_Data_Points * Resampling_Factor);
            CubicSpline CubicSpline_Data = CubicSpline.InterpolateNaturalSorted(X, Y);
            double[] New_X = Resample_Grid(X, Resampling_Factor, Original_Data_Points);
            double[] New_Y = new double[Resample_Data_Length];
            double Last_X = X[Original_Data_Points - 1];
            for (int i = 0; i < Resample_Data_Length; i++)
            {
                //Points after the last sample hold its value instead of extrapolating the curve
                New_Y[i] = CubicSpline_Data.Interpolate(System.Math.Min(New_X[i], Last_X));
            }
            return (New_X, New_Y);
        }
    }
}
