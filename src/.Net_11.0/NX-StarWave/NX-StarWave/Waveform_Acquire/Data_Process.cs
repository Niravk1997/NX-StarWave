using MahApps.Metro.Controls;
using NX_StarWave.Waveform_Model_Classes;
using Oscilloscope_Waveform_Data_Process;
using System;
using System.Collections.Concurrent;
using System.Timers;
using System.Windows.Threading;

namespace NX_StarWave
{
    public partial class NX_StarWave_Window : MetroWindow
    {
        private System.Timers.Timer DataProcess_Timer;

        private Tektronix_TDS_Waveform_Data_Process Waveform_Data = new Tektronix_TDS_Waveform_Data_Process();

        private BlockingCollection<All_Channels_Waveform_Data> Channels_Waveform_Data = new BlockingCollection<All_Channels_Waveform_Data>();

        private void Initialize_DataProcess_Timer()
        {
            DataProcess_Timer = new Timer();
            DataProcess_Timer.Interval = 1;
            DataProcess_Timer.Elapsed += DataProcess;
            DataProcess_Timer.AutoReset = false;
            DataProcess_Timer.Enabled = false;
        }

        private void DataProcess(Object source, ElapsedEventArgs e)
        {
            while (Channels_Waveform_Data.Count > 0)
            {
                All_Channels_Waveform_Data Channels_Data = Channels_Waveform_Data.Take();

                Channel_Waveform_Data CH1_Data = Process_Channel(1, Channels_Data.CH1);
                Channel_Waveform_Data CH2_Data = Process_Channel(2, Channels_Data.CH2);
                Channel_Waveform_Data CH3_Data = Process_Channel(3, Channels_Data.CH3);
                Channel_Waveform_Data CH4_Data = Process_Channel(4, Channels_Data.CH4);

                Insert_Data_into_Graphs(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
                Waveform_Player_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            }
        }

        private const int Minimum_Valid_Data_Points = 90;

        private Channel_Waveform_Data Process_Channel(int Channel_Number, global::NX_StarWave.Waveform_Model_Classes.Waveform_Data Raw)
        {
            Channel_Waveform_Data Data = new Channel_Waveform_Data(false, System.Array.Empty<double>(), System.Array.Empty<double>(), 0, 0, 0, 0, "");
            if (!Raw.data_valid)
            {
                return Data;
            }
            try
            {
                (Data.X_Data, Data.Y_Data, Data.Total_Time, Data.Start_Time, Data.Stop_Time, Data.Data_Points, Data.Channel_Info) = Waveform_Data.Process_Waveform_Data(Raw.WFMPre, Raw.Curve);
            }
            catch (Exception Ex)
            {
                insert_Log("Could not process Channel " + Channel_Number + " Waveform Data.", 1);
                insert_Log(Ex.Message, 1);
                return Data; //Valid stays false; don't also log the misleading "Data Points" hint below
            }
            if (Data.Data_Points >= Minimum_Valid_Data_Points)
            {
                Data.Valid = true;
            }
            else
            {
                insert_Log("Could not process Channel " + Channel_Number + " Waveform Data.", 1);
                insert_Log("Check Data Points Start & Stop Values are within Horizontal Record Length.", 2);
            }
            return Data;
        }

        public void insert_Graph_Data_Passthrough_from_SQLTable(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            if (Dispatcher.Thread == System.Threading.Thread.CurrentThread)
            {
                try
                {
                    Insert_Data_into_Graphs(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
                }
                catch (Exception Ex)
                {
                    insert_Log(Ex.Message, 1);
                }
            }
            else
            {
                Dispatcher.Invoke(DispatcherPriority.Normal, (System.Threading.ThreadStart)(delegate
                {
                    try
                    {
                        Insert_Data_into_Graphs(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
                    }
                    catch (Exception Ex)
                    {
                        insert_Log(Ex.Message, 1);
                    }
                }));
            }
        }

        private void Insert_Data_into_Graphs(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            YT_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            XY_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            Single_Math_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            Dual_Math_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            Histogram_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            FFT_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            FFT_Waveform_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            FFT_Waterfall_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            FFT_ColorGraded_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            Data_Log_Graphs_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            Waveform_Calculator_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            NodeNetwork_Calculator_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            NodifyMath_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
            Web_Server_Data_Passthrough(CH1_Data, CH2_Data, CH3_Data, CH4_Data);
        }

        public void YT_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Channel_1_YT?.Waveform_Data_Queue.Add(CH1_Data); } catch (Exception) { } //Channel 1 Data Required
            try { Channel_2_YT?.Waveform_Data_Queue.Add(CH2_Data); } catch (Exception) { } //Channel 2 Data Required
            try { Channel_3_YT?.Waveform_Data_Queue.Add(CH3_Data); } catch (Exception) { } //Channel 3 Data Required
            try { Channel_4_YT?.Waveform_Data_Queue.Add(CH4_Data); } catch (Exception) { } //Channel 4 Data Required

            try { All_Channels_YT?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { All_Channels_YT_Square?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { All_Channels_YT_Stack?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { All_Channels_YT_Seperate?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
        }

        public void XY_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { XY_Window_1?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { XY_Window_2?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { XY_Window_3?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { XY_Window_4?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required

            try { XY_Waveform_Window_1?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { XY_Waveform_Window_2?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { XY_Waveform_Window_3?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { XY_Waveform_Window_4?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
        }

        public void Single_Math_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Math_YT_Window_1?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { Math_YT_Window_2?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { Math_YT_Window_3?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { Math_YT_Window_4?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
        }

        public void Dual_Math_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Math_FFT_Window_1?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { Math_FFT_Window_2?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { Math_FFT_Window_3?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
            try { Math_FFT_Window_4?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
        }

        public void Histogram_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Channel_1_Histogram?.Waveform_Data_Queue.Add(CH1_Data); } catch (Exception) { } //Channel 1 Data Required
            try { Channel_2_Histogram?.Waveform_Data_Queue.Add(CH2_Data); } catch (Exception) { } //Channel 2 Data Required
            try { Channel_3_Histogram?.Waveform_Data_Queue.Add(CH3_Data); } catch (Exception) { } //Channel 3 Data Required
            try { Channel_4_Histogram?.Waveform_Data_Queue.Add(CH4_Data); } catch (Exception) { } //Channel 4 Data Required
        }

        public void FFT_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { FFT_Channel_1?.Waveform_Data_Queue.Add(CH1_Data); } catch (Exception) { } //Channel 1 Data Required
            try { FFT_Channel_2?.Waveform_Data_Queue.Add(CH2_Data); } catch (Exception) { } //Channel 2 Data Required
            try { FFT_Channel_3?.Waveform_Data_Queue.Add(CH3_Data); } catch (Exception) { } //Channel 3 Data Required
            try { FFT_Channel_4?.Waveform_Data_Queue.Add(CH4_Data); } catch (Exception) { } //Channel 4 Data Required
        }

        public void FFT_Waveform_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { FFT_Waveform_Channel_1?.Waveform_Data_Queue.Add(CH1_Data); } catch (Exception) { } //Channel 1 Data Required
            try { FFT_Waveform_Channel_2?.Waveform_Data_Queue.Add(CH2_Data); } catch (Exception) { } //Channel 2 Data Required
            try { FFT_Waveform_Channel_3?.Waveform_Data_Queue.Add(CH3_Data); } catch (Exception) { } //Channel 3 Data Required
            try { FFT_Waveform_Channel_4?.Waveform_Data_Queue.Add(CH4_Data); } catch (Exception) { } //Channel 4 Data Required
        }

        public void FFT_Waterfall_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { FFT_Waterfall_Channel_1?.Waveform_Data_Queue.Add(CH1_Data); } catch (Exception) { } //Channel 1 Data Required
            try { FFT_Waterfall_Channel_2?.Waveform_Data_Queue.Add(CH2_Data); } catch (Exception) { } //Channel 2 Data Required
            try { FFT_Waterfall_Channel_3?.Waveform_Data_Queue.Add(CH3_Data); } catch (Exception) { } //Channel 3 Data Required
            try { FFT_Waterfall_Channel_4?.Waveform_Data_Queue.Add(CH4_Data); } catch (Exception) { } //Channel 4 Data Required
        }

        public void FFT_ColorGraded_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Color_Graded_FFT_Channel_1?.Waveform_Data_Queue.Add(CH1_Data); } catch (Exception) { } //Channel 1 Data Required
            try { Color_Graded_FFT_Channel_2?.Waveform_Data_Queue.Add(CH2_Data); } catch (Exception) { } //Channel 2 Data Required
            try { Color_Graded_FFT_Channel_3?.Waveform_Data_Queue.Add(CH3_Data); } catch (Exception) { } //Channel 3 Data Required
            try { Color_Graded_FFT_Channel_4?.Waveform_Data_Queue.Add(CH4_Data); } catch (Exception) { } //Channel 4 Data Required
        }

        public void Data_Log_Graphs_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Channel_1_DataLog?.Data_Queue.Add(CH1_Data.Y_Data); } catch (Exception) { } //Channel 1 Data Required
            try { Channel_2_DataLog?.Data_Queue.Add(CH2_Data.Y_Data); } catch (Exception) { } //Channel 2 Data Required
            try { Channel_3_DataLog?.Data_Queue.Add(CH3_Data.Y_Data); } catch (Exception) { } //Channel 3 Data Required
            try { Channel_4_DataLog?.Data_Queue.Add(CH4_Data.Y_Data); } catch (Exception) { } //Channel 4 Data Required
        }

        public void Waveform_Calculator_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Waveform_Calculator_Window?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
        }

        public void NodifyMath_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { NodifyMath_Window?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { }
        }

        public void NodeNetwork_Calculator_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { NodeNetwork_Calculator_Window?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
        }

        public void Waveform_Player_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Waveform_Player_Window?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
        }

        public void Web_Server_Data_Passthrough(Channel_Waveform_Data CH1_Data, Channel_Waveform_Data CH2_Data, Channel_Waveform_Data CH3_Data, Channel_Waveform_Data CH4_Data)
        {
            try { Waveform_Web_Server?.All_Channels_Data_Queue.Add(new All_Channels_Data(CH1_Data, CH2_Data, CH3_Data, CH4_Data)); } catch (Exception) { } //All Channels Data Required
        }
    }
}
