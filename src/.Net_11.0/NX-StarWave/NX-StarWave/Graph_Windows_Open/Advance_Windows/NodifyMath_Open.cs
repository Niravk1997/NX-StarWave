using MahApps.Metro.Controls;
using NodifyMath;
using System;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace NX_StarWave
{
    public partial class NX_StarWave_Window : MetroWindow
    {
        private NodifyMath_Window NodifyMath_Window;
        private bool NodifyMath_Window_isOpen = false;

        private void Initialize_NodifyMath_EventHandler()
        {
            AddHandler(Math_Graph_Control.Math_Graph_Control.NodifyMath_Open_Event, new RoutedEventHandler(NodifyMath_Open_Click));
        }

        private void NodifyMath_Open_Click(object sender, RoutedEventArgs e)
        {
            if (NodifyMath_Window != null || NodifyMath_Window_isOpen)
            {
                insert_Log("NodifyMath Window is already open.", 2);
                return;
            }
            NodifyMath_Window_isOpen = true;
            NodifyMath_Graph_Selected = Graph_Selected;

            string CH1 = Channel_1_Color.ToString(), CH2 = Channel_2_Color.ToString(), CH3 = Channel_3_Color.ToString(), CH4 = Channel_4_Color.ToString();

            //Own UI thread, like every other NX-StarWave window
            Thread Window_Thread = new Thread(new ThreadStart(() =>
            {
                try
                {
                    NodifyMath_Window = new NodifyMath_Window(CH1, CH2, CH3, CH4);
                    NodifyMath_Window.Show();
                    NodifyMath_Window.Closed += NodifyMath_Close;
                    Dispatcher.Run();
                }
                catch (Exception Ex)
                {
                    if (NodifyMath_Window != null) { NodifyMath_Window.Closed -= NodifyMath_Close; }
                    NodifyMath_Window = null;
                    NodifyMath_Window_isOpen = false;
                    this.Dispatcher.BeginInvoke(DispatcherPriority.Normal, (Action)(() => { NodifyMath_Graph_Selected = Graph_Not_Selected; }));
                    insert_Log(Ex.ToString(), 1);
                    NX_StarWave.Misc.Crash_Log.Show("The NodifyMath window could not be opened.", Ex);
                }
            }));
            Window_Thread.CurrentCulture = CultureInfo.CreateSpecificCulture("en-US");
            Window_Thread.CurrentUICulture = CultureInfo.CreateSpecificCulture("en-US");
            Window_Thread.SetApartmentState(ApartmentState.STA);
            Window_Thread.IsBackground = true;
            Window_Thread.Start();
            insert_Log("NodifyMath Window has been opened.", 0);
        }

        private void NodifyMath_Close(object sender, EventArgs e)
        {
            NodifyMath_Window.Closed -= NodifyMath_Close;
            NodifyMath_Window.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
            NodifyMath_Window = null;
            NodifyMath_Window_isOpen = false;
            this.Dispatcher.BeginInvoke(DispatcherPriority.Normal, (Action)(() => { NodifyMath_Graph_Selected = Graph_Not_Selected; }));
            insert_Log("NodifyMath Window has been closed.", 0);
        }
    }
}
