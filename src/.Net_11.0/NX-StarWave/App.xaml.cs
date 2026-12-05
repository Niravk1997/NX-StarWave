using NodeNetwork;
using System;
using System.Globalization;
using System.Reflection;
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

            Force_Menus_Open_Right();

            base.OnStartup(e);
            NNViewRegistrar.RegisterSplat();
        }

        /// <summary>
        /// WPF opens menus, submenus and drop-downs to the left when Windows is set to "right-handed" (Tablet PC
        /// Settings > Other > Handedness, on by default on many touch/pen laptops). WPF has no public way to override it, so
        /// set the cached SystemParameters value to left-handed (menus open to the right) and reapply it if Windows
        /// changes the setting while the app runs. Does nothing if a future WPF renames the field.
        /// </summary>
        private static void Force_Menus_Open_Right()
        {
            try
            {
                FieldInfo field = typeof(SystemParameters).GetField("_menuDropAlignment", BindingFlags.NonPublic | BindingFlags.Static);
                if (field == null || field.FieldType != typeof(bool)) return;
                void Apply()
                {
                    // Reading the property first fills WPF's cache, so the value written below is the one it keeps using.
                    if (SystemParameters.MenuDropAlignment) field.SetValue(null, false);
                }
                Apply();
                SystemParameters.StaticPropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(SystemParameters.MenuDropAlignment)) Apply();
                };
            }
            catch (Exception) { }
        }
    }
}
