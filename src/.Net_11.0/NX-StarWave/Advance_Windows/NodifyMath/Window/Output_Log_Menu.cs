using MahApps.Metro.Controls;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace NodifyMath
{
    public partial class NodifyMath_Window : MetroWindow
    {
        //Auto clear the output log after a specific amount of items inside the log has been reached.
        private int Auto_Clear_Output_Log_Count = 40; //This integer variable is thread safe, interlocked.exchange is used.

        // Readable on both the light and the dark theme (black, blue and dark violet were invisible on dark)
        private static readonly Brush Log_Error = Log_Brush("#FFE5484D"), Log_Success = Log_Brush("#FF2EA043"), Log_Warning = Log_Brush("#FFD18616"),
                                      Log_Note = Log_Brush("#FF3B8EEA"), Log_Benchmark = Log_Brush("#FFA371F7"), Log_Preamble = Log_Brush("#FF8E6AD8"),
                                      Log_Time = Log_Brush("#FF8B949E");

        private static Brush Log_Brush(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        /// <summary>
        /// Adds a line to the output log (any thread). Codes: 0 success, 1 error, 2 warning, 3 note, 4 plain,
        /// 5 success (no label), 6 warning (no label), 7 benchmark, 8 waveform preamble.
        /// The log keeps the newest entries (Output Log > Keep Last); older ones drop off the top.
        /// </summary>
        public void Insert_Log(string Message, int Code)
        {
            string date = DateTime.Now.ToString("yyyy-MM-dd h:mm:ss tt");
            Brush color = null; // null = normal text color of the theme
            string status = "";
            switch (Code)
            {
                case 0: status = "[Success]"; color = Log_Success; break;
                case 1: status = "[Error]"; color = Log_Error; break;
                case 2: status = "[Warning]"; color = Log_Warning; break;
                case 3: color = Log_Note; break;
                case 5: color = Log_Success; break;
                case 6: color = Log_Warning; break;
                case 7: color = Log_Benchmark; break;
                case 8: color = Log_Preamble; break;
            }
            //BeginInvoke: logging from the node engine thread must never wait for the UI thread
            this.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new ThreadStart(delegate
            {
                int keep = Math.Max(1, Auto_Clear_Output_Log_Count);
                while (Output_Log.Count >= keep) Output_Log.RemoveAt(0);

                var line = new TextBlock { FontSize = 12, Margin = new Thickness(2, 0, 2, 0) };
                line.Inlines.Add(new Run("[" + date + "] ") { Foreground = Log_Time });
                if (status.Length > 0) line.Inlines.Add(new Run(status + " ") { Foreground = color, FontWeight = FontWeights.SemiBold });
                var text = new Run((Message ?? "").Trim());
                if (color != null) text.Foreground = color;
                line.Inlines.Add(text);
                Output_Log.Add(line);
                if (Auto_Scroll.IsChecked)
                {
                    Output_Log_Scroll.ScrollToBottom();
                }
            }));
        }

        private void Auto_Scroll_Click(object sender, RoutedEventArgs e)
        {
            if (Auto_Scroll.IsChecked == true)
            {
                Insert_Log("Output Log Auto Scroll Enabled.", 0);
            }
            else
            {
                Insert_Log("Output Log Auto Scroll Disabled.", 0);
            }
        }

        private void Auto_Clear_20_Click(object sender, RoutedEventArgs e)
        {
            Interlocked.Exchange(ref Auto_Clear_Output_Log_Count, 20);
            Insert_Log("Output Log keeps the last " + Auto_Clear_Output_Log_Count + " entries.", 0);
            Auto_Clear_20.IsChecked = true;
            Auto_Clear_40.IsChecked = false;
            Auto_Clear_80.IsChecked = false;
            Auto_Clear_100.IsChecked = false;
        }

        private void Auto_Clear_40_Click(object sender, RoutedEventArgs e)
        {
            Interlocked.Exchange(ref Auto_Clear_Output_Log_Count, 40);
            Insert_Log("Output Log keeps the last " + Auto_Clear_Output_Log_Count + " entries.", 0);
            Auto_Clear_20.IsChecked = false;
            Auto_Clear_40.IsChecked = true;
            Auto_Clear_80.IsChecked = false;
            Auto_Clear_100.IsChecked = false;
        }

        private void Auto_Clear_80_Click(object sender, RoutedEventArgs e)
        {
            Interlocked.Exchange(ref Auto_Clear_Output_Log_Count, 80);
            Insert_Log("Output Log keeps the last " + Auto_Clear_Output_Log_Count + " entries.", 0);
            Auto_Clear_20.IsChecked = false;
            Auto_Clear_40.IsChecked = false;
            Auto_Clear_80.IsChecked = true;
            Auto_Clear_100.IsChecked = false;
        }

        private void Auto_Clear_100_Click(object sender, RoutedEventArgs e)
        {
            Interlocked.Exchange(ref Auto_Clear_Output_Log_Count, 100);
            Insert_Log("Output Log keeps the last " + Auto_Clear_Output_Log_Count + " entries.", 0);
            Auto_Clear_20.IsChecked = false;
            Auto_Clear_40.IsChecked = false;
            Auto_Clear_80.IsChecked = false;
            Auto_Clear_100.IsChecked = true;
        }

        private void Save_Log_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var Save_Data_Text_Window = new SaveFileDialog
                {
                    FileName = "Output Log_" + DateTime.Now.ToString("yyyy-MM-dd h-mm-ss tt") + ".txt",
                    Filter = "Normal text Files (*.txt)|*.txt;*.txt" +
                      "|All files (*.*)|*.*"
                };

                if (Save_Data_Text_Window.ShowDialog() is true)
                {
                    using (TextWriter datatotxt = new StreamWriter(Save_Data_Text_Window.FileName, false))
                    {
                        for (int i = 0; i < Output_Log.Count; i++)
                        {
                            datatotxt.WriteLine(Output_Log.ElementAt(i).Text);
                        }
                    }
                }
            }
            catch (Exception Ex)
            {
                Insert_Log("Could not save Output Log to text file.", 1);
                Insert_Log(Ex.Message, 1);
            }
        }

        private void Clear_Log_Click(object sender, RoutedEventArgs e)
        {
            Output_Log.Clear();
        }
    }
}
