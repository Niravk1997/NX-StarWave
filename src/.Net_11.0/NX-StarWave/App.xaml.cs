using NodeNetwork;
using System;
using System.Globalization;
using System.Windows;

namespace NX_StarWave
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // Instrument responses and the app's text boxes all use '.' as the decimal separator.
            // Without this, double.Parse fails or misreads values on PCs set to locales such as
            // French (Canada) or German, where the decimal separator is ','.
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            //Record anything that would otherwise crash the app silently
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
                NX_StarWave.Misc.Crash_Log.Write("Unhandled exception (application terminating: " + args.IsTerminating + ")", args.ExceptionObject as Exception ?? new Exception(args.ExceptionObject?.ToString()));
            DispatcherUnhandledException += (s, args) =>
            {
                NX_StarWave.Misc.Crash_Log.Show("An unexpected error occurred in the main window.", args.Exception);
                args.Handled = true;
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                NX_StarWave.Misc.Crash_Log.Write("Unobserved task exception", args.Exception);
                args.SetObserved();
            };

            base.OnStartup(e);
            NNViewRegistrar.RegisterSplat();
        }
    }
}
