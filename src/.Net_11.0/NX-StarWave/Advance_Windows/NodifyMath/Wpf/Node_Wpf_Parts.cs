using FFT;
using Histogram;
using Histogram_2_Input;
using Node_Model_Classes;
using NX_StarWave;
using NX_StarWave.Waveform_Model_Classes;
using Scope_Display;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Media;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using YT;

namespace NodifyMath
{
    //---------------------------------------------------------------- canvas position, selection, anchors

    public abstract partial class Flow_Node
    {
        /// <summary>Position on the Nodify canvas (backed by X / Y so layouts and tests stay WPF-free).</summary>
        /// <remarks>
        /// Rounded to whole units: a node dropped at a fractional position (drag from the list, right-click "Add
        /// Node Here", double-click) drew its 1-pixel border between two pixels, and WPF could blend an edge away.
        /// </remarks>
        public Point Location
        {
            get => new Point(X, Y);
            set { X = Math.Round(value.X); Y = Math.Round(value.Y); }
        }

        partial void On_Position_Changed() => Raise(nameof(Location));

        private Size Size_;
        /// <summary>On-screen size, reported by the Nodify container (minimap, auto layout).</summary>
        public Size Size
        {
            get => Size_;
            set => Set(ref Size_, value);
        }

        private bool Is_Selected_;
        public bool Is_Selected
        {
            get => Is_Selected_;
            set => Set(ref Is_Selected_, value);
        }

        private ICommand Toggle_Collapsed_Command_;
        public ICommand Toggle_Collapsed_Command => Toggle_Collapsed_Command_ ??= new Relay_Command(() => Is_Collapsed = !Is_Collapsed);
    }

    public sealed partial class Flow_Port
    {
        private Point Anchor_;
        /// <summary>Where wires attach on screen (written by the Nodify connector).</summary>
        public Point Anchor
        {
            get => Anchor_;
            set => Set(ref Anchor_, value);
        }
    }

    public abstract partial class Waveform_Node
    {
        private ICommand Toggle_Settings_Command_;
        public ICommand Toggle_Settings_Command => Toggle_Settings_Command_ ??= new Relay_Command(() => Show_Settings = !Show_Settings);

        internal static Channel_Waveform_Data To_Channel_Data(Node_Waveform_Model w) =>
            w == null ? null : new Channel_Waveform_Data(true, w.X_Values, w.Y_Values, w.Total_Time, w.Start_Time, w.Stop_Time, w.Data_points, w.Units);

        protected string Window_Title(string suffix = "") =>
            (Communication_Selected.Company_Name + " " + Communication_Selected.Oscilloscope_Model + " " + Title + suffix).Trim();
    }

    //---------------------------------------------------------------- math nodes: YT / histogram / FFT windows of the result

    public abstract partial class Waveform_Math_Node
    {
        public Graph_Window_Slot YT_Window { get; } = new Graph_Window_Slot();
        public Graph_Window_Slot Histogram_Window { get; } = new Graph_Window_Slot();
        public Graph_Window_Slot FFT_Window { get; } = new Graph_Window_Slot();

        private ICommand Open_YT_Command_, Open_Histogram_Command_, Open_FFT_Command_;
        public ICommand Open_YT_Command => Open_YT_Command_ ??= new Relay_Command(() =>
            YT_Window.Open(() => new YT_Plotter(Window_Title(), Title, Background_Hex, Title, Units, To_Channel_Data(Latest_Waveform)), (m, l) => Log(m, l)));
        public ICommand Open_Histogram_Command => Open_Histogram_Command_ ??= new Relay_Command(() =>
            Histogram_Window.Open(() => new Histogram_Plotter(Window_Title(), Title, Background_Hex, Units, Title, To_Channel_Data(Latest_Waveform)), (m, l) => Log(m, l)));
        public ICommand Open_FFT_Command => Open_FFT_Command_ ??= new Relay_Command(() =>
            FFT_Window.Open(() => new FFT_Plotter(Window_Title(), Title, Background_Hex, Units, To_Channel_Data(Latest_Waveform)), (m, l) => Log(m, l)));

        partial void On_Result_Wpf(Node_Waveform_Model result)
        {
            if (!(YT_Window.Is_Open || Histogram_Window.Is_Open || FFT_Window.Is_Open)) return;
            var data = To_Channel_Data(result);
            YT_Window.Send(w => ((YT_Plotter)w).Waveform_Data_Queue.Add(data));
            Histogram_Window.Send(w => ((Histogram_Plotter)w).Waveform_Data_Queue.Add(data));
            FFT_Window.Send(w => ((FFT_Plotter)w).Waveform_Data_Queue.Add(data));
        }

        protected internal override void On_Removed()
        {
            YT_Window.Close();
            Histogram_Window.Close();
            FFT_Window.Close();
        }
    }

    //---------------------------------------------------------------- graph nodes

    public sealed partial class Graph_Node
    {
        public Graph_Window_Slot Window { get; } = new Graph_Window_Slot();

        private ICommand Open_Graph_Command_;
        public ICommand Open_Graph_Command => Open_Graph_Command_ ??= new Relay_Command(Open_Graph);

        public bool Is_Histogram => Kind == Graph_Kind.Histogram || Kind == Graph_Kind.Histogram_2_Inputs;
        public bool Has_Two_Inputs => Kind == Graph_Kind.Histogram_2_Inputs;
        public bool Is_Scope_Display => Kind == Graph_Kind.Scope_Display;
        public bool Is_Single_Input_Settings => !Is_Scope_Display;

        /// <summary>Name + color rows for the scope display's settings panel.</summary>
        public IReadOnlyList<Input_Row> Input_Rows => Input_Rows_ ??= Inputs.Select((p, i) => new Input_Row(p, Settings[i])).ToList();
        private List<Input_Row> Input_Rows_;

        public sealed class Input_Row
        {
            public Flow_Port Port { get; }
            public Input_Settings Settings { get; }
            public Input_Row(Flow_Port port, Input_Settings settings) { Port = port; Settings = settings; }
        }

        public string Kind_Name => Kind switch
        {
            Graph_Kind.YT => "YT Graph",
            Graph_Kind.FFT => "FFT Graph",
            Graph_Kind.Histogram => "Histogram",
            Graph_Kind.Scope_Display => "Scope Display",
            _ => "Histogram (2 inputs)",
        };

        private void Open_Graph()
        {
            string name_1 = Inputs[0].Name;
            string color_1 = Settings[0].Color;
            Func<Window> create = Kind switch
            {
                Graph_Kind.YT => () => new YT_Plotter(Window_Title(), name_1, color_1, name_1, Units, To_Channel_Data(Latest_Inputs[0])),
                Graph_Kind.FFT => () => new FFT_Plotter(Window_Title(), name_1, color_1, Units, To_Channel_Data(Latest_Inputs[0])),
                Graph_Kind.Histogram => () => new Histogram_Plotter(Window_Title(), name_1, color_1, Units, name_1, To_Channel_Data(Latest_Inputs[0]), Settings[0].Bucket_Count),
                Graph_Kind.Scope_Display => () => new Scope_Display_Window(Window_Title(" - Scope Display"),
                                                                          Inputs.Select(p => p.Name).ToArray(), Settings.Select(x => x.Color).ToArray(), Units,
                                                                          Latest_Inputs.Select(To_Channel_Data).ToArray()),
                _ => () => new Histogram_2_Input_Window(Window_Title(), Units, Title, Settings[0].Bucket_Count, Settings[1].Bucket_Count,
                                                        Inputs[0].Name, Inputs[1].Name, Settings[0].Color, Settings[1].Color,
                                                        To_Channel_Data(Latest_Inputs[0]), To_Channel_Data(Latest_Inputs[1])),
            };
            Window.Open(create, (m, l) => Log(m, l), on_Main_Thread: Kind == Graph_Kind.Scope_Display);
        }

        partial void On_Display_Wpf(int input_Index, Node_Waveform_Model value)
        {
            if (!Window.Is_Open) return;
            var data = To_Channel_Data(value);
            Window.Send(w =>
            {
                switch (w)
                {
                    case YT_Plotter yt: yt.Waveform_Data_Queue.Add(data); break;
                    case FFT_Plotter fft: fft.Waveform_Data_Queue.Add(data); break;
                    case Histogram_Plotter h: h.Waveform_Data_Queue.Add(data); break;
                    case Scope_Display_Window scope: scope.Post(input_Index, data); break;
                    case Histogram_2_Input_Window h2:
                        if (input_Index == 0) h2.Input_1_Data_Queue.Add(data); else h2.Input_2_Data_Queue.Add(data);
                        break;
                }
            });
        }

        protected internal override void On_Removed() => Window.Close();
    }

    //---------------------------------------------------------------- graph window on its own UI thread

    /// <summary>
    /// One graph window opened from a node. Like the rest of NX-StarWave, each graph window runs on its own
    /// UI thread; failures while creating it are logged instead of crashing the application.
    /// </summary>
    public sealed class Graph_Window_Slot : Observable_Object
    {
        private volatile Window Window_;
        private bool Is_Open_;
        public bool Is_Open
        {
            get => Is_Open_;
            private set => Set(ref Is_Open_, value);
        }

        public void Open(Func<Window> create, Action<string, int> log, bool on_Main_Thread = false)
        {
            if (Is_Open)
            {
                SystemSounds.Exclamation.Play();
                return;
            }
            Is_Open = true;
            if (on_Main_Thread)
            {
                Open_On_Main_Thread(create, log);
                return;
            }
            var thread = new Thread(() =>
            {
                Window window = null;
                try
                {
                    window = create();
                    window.Closed += (s, e) =>
                    {
                        Window_ = null;
                        Is_Open = false;
                        window.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
                    };
                    Window_ = window;
                    window.Show();
                    Dispatcher.Run();
                }
                catch (Exception ex)
                {
                    Window_ = null;
                    Is_Open = false;
                    log?.Invoke("Graph window failed: " + ex.Message, 1);
                    NX_StarWave.Misc.Crash_Log.Write("NodifyMath graph window", ex);
                }
            });
            thread.CurrentCulture = CultureInfo.CreateSpecificCulture("en-US");
            thread.CurrentUICulture = CultureInfo.CreateSpecificCulture("en-US");
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
        }

        /// <summary>
        /// For windows that contain an AvalonDock DockingManager. AvalonDock keeps every DockingManager in one static
        /// list and walks all of them from a focus hook on the thread of the first one (the main window's). A
        /// DockingManager on another thread then throws "the calling thread cannot access this object" on the main
        /// thread as soon as focus changes there, which closed the whole application. On the main thread it is safe.
        /// </summary>
        private void Open_On_Main_Thread(Func<Window> create, Action<string, int> log)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                Is_Open = false;
                log?.Invoke("Graph window failed: no application dispatcher.", 1);
                return;
            }
            dispatcher.BeginInvoke(new Action(() =>
            {
                Window window = null;
                try
                {
                    window = create();
                    window.Closed += (s, e) =>
                    {
                        Window_ = null;
                        Is_Open = false;
                    };
                    Window_ = window;
                    window.Show();
                }
                catch (Exception ex)
                {
                    Window_ = null;
                    Is_Open = false;
                    try { window?.Close(); } catch (Exception) { }
                    log?.Invoke("Graph window failed: " + ex.Message, 1);
                    NX_StarWave.Misc.Crash_Log.Write("NodifyMath graph window", ex);
                }
            }));
        }

        /// <summary>Runs an action against the open window (its data queues are thread-safe).</summary>
        public void Send(Action<Window> action)
        {
            var window = Window_;
            if (window == null) return;
            try { action(window); }
            catch (Exception) { /* window closing */ }
        }

        public void Close()
        {
            var window = Window_;
            if (window == null) return;
            try { window.Dispatcher.BeginInvoke(new Action(() => window.Close())); }
            catch (Exception) { }
        }
    }
}
