using System;
using System.IO;
using System.Windows;

namespace NX_StarWave.Misc
{
    /// <summary>
    /// Last-resort error reporting. Writes full exception details to
    /// %LOCALAPPDATA%\NX-StarWave\crash.log so failures can be diagnosed instead of the app just vanishing.
    /// </summary>
    public static class Crash_Log
    {
        private static readonly object Write_Lock = new object();

        public static string Log_Path { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NX-StarWave", "crash.log");

        public static void Write(string context, Exception ex)
        {
            try
            {
                lock (Write_Lock)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Log_Path));
                    File.AppendAllText(Log_Path,
                        "==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + context + Environment.NewLine +
                        ex + Environment.NewLine + Environment.NewLine);
                }
            }
            catch
            {
                //Never let error reporting itself crash the app
            }
        }

        public static void Show(string context, Exception ex)
        {
            Write(context, ex);
            try
            {
                MessageBox.Show(context + Environment.NewLine + Environment.NewLine +
                                ex.GetBaseException().GetType().Name + ": " + ex.GetBaseException().Message + Environment.NewLine + Environment.NewLine +
                                "Details were saved to:" + Environment.NewLine + Log_Path,
                                "NX-StarWave", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// Wraps the body of a window's UI thread. Before this, an exception while creating a window on its
    /// own thread was unhandled and terminated the whole application.
    /// </summary>
    public static class Window_Thread_Guard
    {
        public static void Run(Action body)
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                Crash_Log.Show("A window failed and was closed. The rest of NX-StarWave is still running.", ex);
            }
        }
    }
}
