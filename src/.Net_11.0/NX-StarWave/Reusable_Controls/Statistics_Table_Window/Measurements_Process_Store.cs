using Auto_Measurements;
using MahApps.Metro.Controls;
using System;

namespace Statistics_Table
{
    public partial class Statistics_Table_Window : MetroWindow
    {
        public string YAxis_Units = "V";

        /// <summary>
        /// Called from the owner's data thread for every record. One analyzer per record, so measurements that share work
        /// (edges, Top/Base) only compute it once.
        /// </summary>
        internal void Statistics_Table_Process_Data(double[] X_Waveform_Values, double[] Y_Waveform_Values, int Data_Points)
            => Statistics_Table_Process_Data(X_Waveform_Values, Y_Waveform_Values, 0, Data_Points);

        /// <summary>Same for samples [start, start + count) (gated measurements, without copying the gate).</summary>
        internal void Statistics_Table_Process_Data(double[] X_Waveform_Values, double[] Y_Waveform_Values, int start, int Data_Points)
        {
            double Date_Time = DateTime.Now.ToOADate();
            Measurement_Row[] rows = Active_Rows; // snapshot; the collection itself is only changed on the UI thread
            if (rows.Length == 0) return;

            Measurement_Settings settings = Settings_Snapshot;
            var analyzer = new Waveform_Analyzer(X_Waveform_Values, Y_Waveform_Values, start, Data_Points, settings);

            foreach (Measurement_Row row in rows)
            {
                Measurement_Result result;
                try { result = analyzer.Measure(row.Info.ID); }
                catch (Exception) { result = Measurement_Result.Invalid; }

                lock (row.Lock)
                {
                    if (result.Is_Valid)
                    {
                        row.Values.Add(result.Value);
                        row.Date_Times.Add(Date_Time);
                        if (settings.Statistics_Per_Cycle) row.Stats.Add(result.Samples);
                        else row.Stats.Add(result.Value);
                        if (row.Plot_Window != null)
                        {
                            try { row.Plot_Window.Measurement_Data_Queue.Add((Date_Time, result.Value)); } catch (Exception) { }
                        }
                    }
                    row.Refresh_Display(result.Value, YAxis_Units);
                }
            }
        }
    }
}
