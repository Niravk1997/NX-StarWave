using NX_StarWave.Signal_Processing;
using MahApps.Metro.Controls;

namespace Anytime_FFT
{
    public partial class FFT : MetroWindow
    {
        private double Total_Time;
        private double Start_Time;
        private double Stop_Time;
        private int Data_Points;
        private string Channel_Info;
        private bool Show_Phase = false;

        private void Information_Tab_Updater(double Total_Time, int Data_Points, string Channel_Info)
        {
            Total_Time_Label.Content = Axis_Scale_Config.Value_SI_Prefix(Total_Time, 4) + "s";
            Data_Points_Label.Content = Data_Points;
            Channel_Info_Label.Content = Channel_Info;
            Magnitude_Max_Label.Content = Axis_Scale_Config.Value_SI_Prefix(FFT_Max, 4) + Y_AXIS_Units;
            Magnitude_Min_Label.Content = Axis_Scale_Config.Value_SI_Prefix(FFT_Min, 4) + Y_AXIS_Units;
            var r = Spectrum;
            Window_Type_Label.Content = r == null ? "" : Window_Functions.Name(r.Window) + ",  RBW " + Axis_Scale_Config.Value_SI_Prefix(r.RBW, 4) + "Hz";
        }
    }
}
