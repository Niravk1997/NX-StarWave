using NodeNetwork_Math;
using System;

namespace NodifyMath
{
    /// <summary>
    /// Settings of remote channels 5 to 12 (other NX-StarWave instances' web servers).
    /// Implements the same interface as NodeMath so the existing Remote Channels Setup window edits it,
    /// and uses the same NX_StarWave_Remote_Channels.config file.
    /// </summary>
    public sealed class Remote_Channels_Settings : Observable_Object, IRemote_Channels_Host
    {
        public const int First_Channel = 5;
        public const int Last_Channel = 12;

        public readonly string[] Names = new string[13];
        public readonly bool[] Enabled = new bool[13];
        public readonly string[] Colors = new string[13];
        public readonly string[] Counter_URLs = new string[13];
        public readonly string[] Waveform_URLs = new string[13];

        private static readonly string[] Default_Colors = { "#FF9400D3", "#FF9400D3", "#FF9400D3", "#FF9400D3", "#FF9400D3", "#FF9400D3", "#FF9400D3", "#FF9400D3" };

        /// <summary>Raised with the channel number when any of its settings change.</summary>
        public event Action<int> Changed;

        public Remote_Channels_Settings()
        {
            for (int ch = First_Channel; ch <= Last_Channel; ch++)
            {
                Names[ch] = "RChannel " + ch; //same defaults as NodeMath
                Colors[ch] = Default_Colors[ch - First_Channel];
                Counter_URLs[ch] = "";
                Waveform_URLs[ch] = "";
            }
        }

        public string Remote_Channels_FileName { get; } = "NX_StarWave_Remote_Channels.config";

        private bool Get_Remote_Channels_Data_;
        public bool Get_Remote_Channels_Data
        {
            get => Get_Remote_Channels_Data_;
            set => Set(ref Get_Remote_Channels_Data_, value);
        }

        public string Remote_CH_5_Name
        {
            get => Names[5];
            set { if (!Equals(Names[5], value)) { Names[5] = value; Raise(); Changed?.Invoke(5); } }
        }

        public bool Remote_CH_5_Enable
        {
            get => Enabled[5];
            set { if (!Equals(Enabled[5], value)) { Enabled[5] = value; Raise(); Changed?.Invoke(5); } }
        }

        public string Remote_CH_5_Color
        {
            get => Colors[5];
            set { if (!Equals(Colors[5], value)) { Colors[5] = value; Raise(); Changed?.Invoke(5); } }
        }

        public string Remote_CH_5_GetCounter_URL
        {
            get => Counter_URLs[5];
            set { if (!Equals(Counter_URLs[5], value)) { Counter_URLs[5] = value; Raise(); Changed?.Invoke(5); } }
        }

        public string Remote_CH_5_GetWaveform_URL
        {
            get => Waveform_URLs[5];
            set { if (!Equals(Waveform_URLs[5], value)) { Waveform_URLs[5] = value; Raise(); Changed?.Invoke(5); } }
        }

        public string Remote_CH_6_Name
        {
            get => Names[6];
            set { if (!Equals(Names[6], value)) { Names[6] = value; Raise(); Changed?.Invoke(6); } }
        }

        public bool Remote_CH_6_Enable
        {
            get => Enabled[6];
            set { if (!Equals(Enabled[6], value)) { Enabled[6] = value; Raise(); Changed?.Invoke(6); } }
        }

        public string Remote_CH_6_Color
        {
            get => Colors[6];
            set { if (!Equals(Colors[6], value)) { Colors[6] = value; Raise(); Changed?.Invoke(6); } }
        }

        public string Remote_CH_6_GetCounter_URL
        {
            get => Counter_URLs[6];
            set { if (!Equals(Counter_URLs[6], value)) { Counter_URLs[6] = value; Raise(); Changed?.Invoke(6); } }
        }

        public string Remote_CH_6_GetWaveform_URL
        {
            get => Waveform_URLs[6];
            set { if (!Equals(Waveform_URLs[6], value)) { Waveform_URLs[6] = value; Raise(); Changed?.Invoke(6); } }
        }

        public string Remote_CH_7_Name
        {
            get => Names[7];
            set { if (!Equals(Names[7], value)) { Names[7] = value; Raise(); Changed?.Invoke(7); } }
        }

        public bool Remote_CH_7_Enable
        {
            get => Enabled[7];
            set { if (!Equals(Enabled[7], value)) { Enabled[7] = value; Raise(); Changed?.Invoke(7); } }
        }

        public string Remote_CH_7_Color
        {
            get => Colors[7];
            set { if (!Equals(Colors[7], value)) { Colors[7] = value; Raise(); Changed?.Invoke(7); } }
        }

        public string Remote_CH_7_GetCounter_URL
        {
            get => Counter_URLs[7];
            set { if (!Equals(Counter_URLs[7], value)) { Counter_URLs[7] = value; Raise(); Changed?.Invoke(7); } }
        }

        public string Remote_CH_7_GetWaveform_URL
        {
            get => Waveform_URLs[7];
            set { if (!Equals(Waveform_URLs[7], value)) { Waveform_URLs[7] = value; Raise(); Changed?.Invoke(7); } }
        }

        public string Remote_CH_8_Name
        {
            get => Names[8];
            set { if (!Equals(Names[8], value)) { Names[8] = value; Raise(); Changed?.Invoke(8); } }
        }

        public bool Remote_CH_8_Enable
        {
            get => Enabled[8];
            set { if (!Equals(Enabled[8], value)) { Enabled[8] = value; Raise(); Changed?.Invoke(8); } }
        }

        public string Remote_CH_8_Color
        {
            get => Colors[8];
            set { if (!Equals(Colors[8], value)) { Colors[8] = value; Raise(); Changed?.Invoke(8); } }
        }

        public string Remote_CH_8_GetCounter_URL
        {
            get => Counter_URLs[8];
            set { if (!Equals(Counter_URLs[8], value)) { Counter_URLs[8] = value; Raise(); Changed?.Invoke(8); } }
        }

        public string Remote_CH_8_GetWaveform_URL
        {
            get => Waveform_URLs[8];
            set { if (!Equals(Waveform_URLs[8], value)) { Waveform_URLs[8] = value; Raise(); Changed?.Invoke(8); } }
        }

        public string Remote_CH_9_Name
        {
            get => Names[9];
            set { if (!Equals(Names[9], value)) { Names[9] = value; Raise(); Changed?.Invoke(9); } }
        }

        public bool Remote_CH_9_Enable
        {
            get => Enabled[9];
            set { if (!Equals(Enabled[9], value)) { Enabled[9] = value; Raise(); Changed?.Invoke(9); } }
        }

        public string Remote_CH_9_Color
        {
            get => Colors[9];
            set { if (!Equals(Colors[9], value)) { Colors[9] = value; Raise(); Changed?.Invoke(9); } }
        }

        public string Remote_CH_9_GetCounter_URL
        {
            get => Counter_URLs[9];
            set { if (!Equals(Counter_URLs[9], value)) { Counter_URLs[9] = value; Raise(); Changed?.Invoke(9); } }
        }

        public string Remote_CH_9_GetWaveform_URL
        {
            get => Waveform_URLs[9];
            set { if (!Equals(Waveform_URLs[9], value)) { Waveform_URLs[9] = value; Raise(); Changed?.Invoke(9); } }
        }

        public string Remote_CH_10_Name
        {
            get => Names[10];
            set { if (!Equals(Names[10], value)) { Names[10] = value; Raise(); Changed?.Invoke(10); } }
        }

        public bool Remote_CH_10_Enable
        {
            get => Enabled[10];
            set { if (!Equals(Enabled[10], value)) { Enabled[10] = value; Raise(); Changed?.Invoke(10); } }
        }

        public string Remote_CH_10_Color
        {
            get => Colors[10];
            set { if (!Equals(Colors[10], value)) { Colors[10] = value; Raise(); Changed?.Invoke(10); } }
        }

        public string Remote_CH_10_GetCounter_URL
        {
            get => Counter_URLs[10];
            set { if (!Equals(Counter_URLs[10], value)) { Counter_URLs[10] = value; Raise(); Changed?.Invoke(10); } }
        }

        public string Remote_CH_10_GetWaveform_URL
        {
            get => Waveform_URLs[10];
            set { if (!Equals(Waveform_URLs[10], value)) { Waveform_URLs[10] = value; Raise(); Changed?.Invoke(10); } }
        }

        public string Remote_CH_11_Name
        {
            get => Names[11];
            set { if (!Equals(Names[11], value)) { Names[11] = value; Raise(); Changed?.Invoke(11); } }
        }

        public bool Remote_CH_11_Enable
        {
            get => Enabled[11];
            set { if (!Equals(Enabled[11], value)) { Enabled[11] = value; Raise(); Changed?.Invoke(11); } }
        }

        public string Remote_CH_11_Color
        {
            get => Colors[11];
            set { if (!Equals(Colors[11], value)) { Colors[11] = value; Raise(); Changed?.Invoke(11); } }
        }

        public string Remote_CH_11_GetCounter_URL
        {
            get => Counter_URLs[11];
            set { if (!Equals(Counter_URLs[11], value)) { Counter_URLs[11] = value; Raise(); Changed?.Invoke(11); } }
        }

        public string Remote_CH_11_GetWaveform_URL
        {
            get => Waveform_URLs[11];
            set { if (!Equals(Waveform_URLs[11], value)) { Waveform_URLs[11] = value; Raise(); Changed?.Invoke(11); } }
        }

        public string Remote_CH_12_Name
        {
            get => Names[12];
            set { if (!Equals(Names[12], value)) { Names[12] = value; Raise(); Changed?.Invoke(12); } }
        }

        public bool Remote_CH_12_Enable
        {
            get => Enabled[12];
            set { if (!Equals(Enabled[12], value)) { Enabled[12] = value; Raise(); Changed?.Invoke(12); } }
        }

        public string Remote_CH_12_Color
        {
            get => Colors[12];
            set { if (!Equals(Colors[12], value)) { Colors[12] = value; Raise(); Changed?.Invoke(12); } }
        }

        public string Remote_CH_12_GetCounter_URL
        {
            get => Counter_URLs[12];
            set { if (!Equals(Counter_URLs[12], value)) { Counter_URLs[12] = value; Raise(); Changed?.Invoke(12); } }
        }

        public string Remote_CH_12_GetWaveform_URL
        {
            get => Waveform_URLs[12];
            set { if (!Equals(Waveform_URLs[12], value)) { Waveform_URLs[12] = value; Raise(); Changed?.Invoke(12); } }
        }
    }
}
