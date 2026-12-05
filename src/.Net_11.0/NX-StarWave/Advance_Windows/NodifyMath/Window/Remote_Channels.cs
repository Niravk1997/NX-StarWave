using MahApps.Metro.Controls;
using Newtonsoft.Json;
using NX_StarWave.Waveform_Model_Classes;
using Remote_Channels_Setup_Window_Config;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;

namespace NodifyMath
{
    public partial class NodifyMath_Window : MetroWindow
    {
        private readonly HttpClient Remote_Client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        private readonly string[] Remote_Last_Counter = Enumerable.Repeat("", 13).ToArray();
        // A channel that can't be reached is logged once (not 100 times a second) and retried once a second
        private readonly bool[] Remote_Failing = new bool[13];
        private readonly DateTime[] Remote_Retry_At = new DateTime[13];
        private System.Timers.Timer Remote_Channels_Timer;
        private Remote_Channels_Setup_Window Remote_Setup_Window;

        private void Initialize_Remote_Channels()
        {
            Remote_Channels_Timer = new System.Timers.Timer(10) { AutoReset = false };
            Remote_Channels_Timer.Elapsed += async (s, e) =>
            {
                // async void: nothing may escape, or it would close the application (for example when the window
                // closes mid-poll and the timer is already disposed).
                try { await Poll_Remote_Channels(); }
                catch (Exception) { }
                try { Remote_Channels_Timer?.Start(); }
                catch (ObjectDisposedException) { }
            };
            Remote_Channels_Timer.Start();
        }

        /// <summary>Same protocol as NodeMath: fetch the counter, and the waveform only when the counter changed.</summary>
        private async Task Poll_Remote_Channels()
        {
            if (!Remote.Get_Remote_Channels_Data)
            {
                await Task.Delay(100);
                return;
            }
            var now = DateTime.UtcNow;
            var tasks = Enumerable.Range(Remote_Channels_Settings.First_Channel, 8)
                .Where(ch => Remote.Enabled[ch] && now >= Remote_Retry_At[ch])
                .Select(async ch =>
                {
                    try
                    {
                        string counter = await Remote_Client.GetStringAsync(Remote.Counter_URLs[ch]);
                        if (counter == Remote_Last_Counter[ch]) return;
                        Remote_Last_Counter[ch] = counter;
                        string json = await Remote_Client.GetStringAsync(Remote.Waveform_URLs[ch]);
                        var w = JsonConvert.DeserializeObject<Wavefrom_Web_Server_Model_Class>(json);
                        //Sample times: start + i * dt, where the reported stop time is start + N * dt
                        double dt = w.Data_Points > 0 ? (w.Stop_Time - w.Start_Time) / w.Data_Points : 0;
                        var x = new double[w.Data_Points];
                        for (int i = 0; i < x.Length; i++) x[i] = w.Start_Time + i * dt;
                        Remote_Channels_Data_Queue.Add(new Remote_Channel_Waveform_Model_Class(ch, w.Total_Time, w.Start_Time, w.Stop_Time, w.Data_Points, w.Channel_Info, x, w.Waveform_Y_Data));
                        if (Remote_Failing[ch])
                        {
                            Remote_Failing[ch] = false;
                            Insert_Log("Remote CH " + ch + ": receiving again.", 0);
                        }
                    }
                    catch (Exception ex)
                    {
                        Remote_Retry_At[ch] = DateTime.UtcNow.AddSeconds(1);
                        Remote_Last_Counter[ch] = "";
                        if (!Remote_Failing[ch])
                        {
                            Remote_Failing[ch] = true;
                            Insert_Log("Remote CH " + ch + ": " + ex.Message + " (retrying every second)", 1);
                        }
                    }
                }).ToArray();
            if (tasks.Length == 0) await Task.Delay(50);
            else await Task.WhenAll(tasks);
        }

        private void Remote_Channels_Config_Window_Open_Click(object sender, RoutedEventArgs e)
        {
            if (Remote_Setup_Window != null)
            {
                Remote_Setup_Window.Activate();
                return;
            }
            Remote_Setup_Window = new Remote_Channels_Setup_Window(Remote) { DataContext = Remote };
            Remote_Setup_Window.Closed += (s, a) => Remote_Setup_Window = null;
            Remote_Setup_Window.Show();
        }

        /// <summary>Reads NX_StarWave_Remote_Channels.config (the file the setup window saves; shared with NodeMath).</summary>
        private void AutoLoad_Remote_Channels_Config()
        {
            try
            {
                string path = NX_StarWave.Communication_Selected.folder_Directory + Remote.Remote_Channels_FileName;
                if (!File.Exists(path)) return;
                var lines = File.ReadLines(path).ToArray();
                if (lines.Length > 0 && lines[0].Split('@').ElementAtOrDefault(1) == "True") Remote.Get_Remote_Channels_Data = true;
                for (int ch = Remote_Channels_Settings.First_Channel; ch <= Remote_Channels_Settings.Last_Channel && ch - 4 < lines.Length; ch++)
                {
                    var f = lines[ch - 4].Split('@');
                    if (f.Length < 5) continue;
                    Remote.Names[ch] = f[0];
                    Remote.Colors[ch] = f[2];
                    Remote.Counter_URLs[ch] = f[3];
                    Remote.Waveform_URLs[ch] = f[4];
                    Remote.Enabled[ch] = f[1] == "True";
                    Remote_Channel_Changed(ch);
                }
                Insert_Log("Loaded remote channels config.", 0);
            }
            catch (Exception ex)
            {
                Insert_Log("Could not load remote channels config: " + ex.Message, 2);
            }
        }
    }
}
