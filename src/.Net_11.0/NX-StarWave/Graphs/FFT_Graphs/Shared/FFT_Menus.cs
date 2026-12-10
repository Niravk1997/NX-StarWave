using MahApps.Metro.Controls;
using NX_StarWave.Signal_Processing;
using System;
using System.Windows.Controls;
using System.Windows.Data;

namespace FFT_Shared
{
    /// <summary>
    /// The Window Type, FFT Length and FFT Average menus, built the same way in every FFT window (each window used
    /// to declare 12 window menu items with 12 click handlers and a 100-line if/else to tick them).
    /// </summary>
    public static class FFT_Menus
    {
        /// <param name="get">Current settings.</param>
        /// <param name="set">Called with the changed settings (on the UI thread).</param>
        /// <param name="average_Count_Owner">Object with an int FFT_Average_Value property for the count box (two-way binding).</param>
        public static void Build(MenuItem window_Menu, MenuItem length_Menu, MenuItem average_Menu,
                                 Func<Spectrum_Settings> get, Action<Spectrum_Settings> set, object average_Count_Owner)
        {
            if (window_Menu != null)
            {
                window_Menu.Items.Clear();
                foreach (var w in Window_Functions.All)
                {
                    var type = w;
                    var item = new MenuItem { Header = Window_Functions.Name(w), IsCheckable = true, ToolTip = Window_Tip(w) };
                    item.Click += (s, e) => set(get() with { Window = type });
                    window_Menu.Items.Add(item);
                }
                window_Menu.SubmenuOpened += (s, e) =>
                {
                    var current = get().Window;
                    foreach (MenuItem item in window_Menu.Items) item.IsChecked = (string)item.Header == Window_Functions.Name(current);
                };
            }

            if (length_Menu != null)
            {
                length_Menu.Items.Clear();
                void Add(int setting, string tip)
                {
                    var item = new MenuItem { Header = Spectrum_Length.Name(setting), IsCheckable = true, Tag = setting, ToolTip = tip };
                    item.Click += (s, e) => set(get() with { Fft_Length = setting });
                    length_Menu.Items.Add(item);
                }
                Add(Spectrum_Length.Whole_Record, "Every sample of the record: bin width = 1 / record time");
                Add(Spectrum_Length.Next_Power_Of_Two, "Zero-pad up to the next power of two: finer bin spacing, same resolution");
                length_Menu.Items.Add(new Separator());
                foreach (int n in Spectrum_Length.Presets)
                    Add(n, "Shorter than the record: uses the middle of the record. Longer: zero-pads.");
                length_Menu.SubmenuOpened += (s, e) =>
                {
                    int current = get().Fft_Length;
                    foreach (var o in length_Menu.Items) if (o is MenuItem item) item.IsChecked = (int)item.Tag == current;
                };
            }

            if (average_Menu != null)
            {
                average_Menu.Items.Clear();
                var off = new MenuItem { Header = "Off", IsCheckable = true };
                var avg = new MenuItem { Header = "RMS average", IsCheckable = true, ToolTip = "Averages power: mean of the first N spectra, then exponential with weight 1/N" };
                var hold = new MenuItem { Header = "Max hold", IsCheckable = true, ToolTip = "Keeps the highest level seen in each bin" };
                off.Click += (s, e) => set(get() with { Average_Mode = Spectrum_Average_Mode.Off });
                avg.Click += (s, e) => set(get() with { Average_Mode = Spectrum_Average_Mode.Power_Average });
                hold.Click += (s, e) => set(get() with { Average_Mode = Spectrum_Average_Mode.Peak_Hold });
                average_Menu.Items.Add(off);
                average_Menu.Items.Add(avg);
                average_Menu.Items.Add(hold);
                average_Menu.Items.Add(new Separator());

                var count = new MenuItem { Header = "Count", StaysOpenOnClick = true };
                var box = new NumericUpDown { Interval = 1, Minimum = 2, Maximum = 10000, Width = 120, Margin = new System.Windows.Thickness(5, 0, 0, 0), InterceptMouseWheel = true };
                box.SetBinding(NumericUpDown.ValueProperty, new Binding("FFT_Average_Value") { Source = average_Count_Owner, Mode = BindingMode.TwoWay });
                count.Items.Add(box);
                average_Menu.Items.Add(count);

                average_Menu.SubmenuOpened += (s, e) =>
                {
                    var mode = get().Average_Mode;
                    off.IsChecked = mode == Spectrum_Average_Mode.Off;
                    avg.IsChecked = mode == Spectrum_Average_Mode.Power_Average;
                    hold.IsChecked = mode == Spectrum_Average_Mode.Peak_Hold;
                };
            }
        }

        private static string Window_Tip(Spectrum_Window w) => w switch
        {
            Spectrum_Window.Rectangular => "Best frequency resolution; use for transients or exactly periodic signals",
            Spectrum_Window.Hann or Spectrum_Window.Hann_Periodic => "General purpose (scope default on many models)",
            Spectrum_Window.Flat_Top => "Most accurate amplitude for tones; widest peaks",
            Spectrum_Window.Blackman_Harris => "Low side lobes: find small tones next to large ones",
            _ => null,
        };

        /// <summary>"50.0 kHz (bin 33.3 kHz)" style text for information panels.</summary>
        public static string Resolution_Text(Spectrum_Result r, Func<double, int, string> si)
        {
            if (r == null) return "";
            return si(r.RBW, 4) + "Hz RBW, " + si(r.Bin_Width, 4) + "Hz bins";
        }

        public static string Length_Text(Spectrum_Result r)
        {
            if (r == null) return "";
            string text = r.Fft_Length.ToString("N0");
            if (r.Zero_Padded) text += " (" + r.Samples_Used.ToString("N0") + " + zero pad)";
            else if (r.First_Sample > 0) text += " (middle of the record)";
            return text;
        }
    }
}
