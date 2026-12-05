using Auto_Measurements;
using MahApps.Metro.Controls;
using Measurement_Plot;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Statistics_Table
{
    public partial class Statistics_Table_Window : MetroWindow
    {
        // New tables open with whatever was picked last in this session.
        private static Measurement_ID[] Last_Selection = (Measurement_ID[])Measurement_Catalog.Default_Selection.Clone();
        private static Measurement_Settings Last_Settings = new Measurement_Settings();

        public ObservableCollection<Measurement_Row> Rows { get; } = new ObservableCollection<Measurement_Row>();
        private volatile Measurement_Row[] Active_Rows = Array.Empty<Measurement_Row>();
        private volatile Measurement_Settings Settings_Snapshot = Last_Settings.Clone();

        private readonly Dictionary<Measurement_ID, MenuItem> Measurement_Menu_Items = new Dictionary<Measurement_ID, MenuItem>();

        private void Initialize_Measurements()
        {
            Build_Measurement_Menu();
            Set_Selection(Last_Selection);
        }

        private void Set_Selection(IEnumerable<Measurement_ID> ids)
        {
            var wanted = ids.Distinct().ToList();
            // Keep existing rows (and their statistics) that are still selected; close plots of removed ones.
            foreach (var row in Rows.Where(r => !wanted.Contains(r.Info.ID)).ToList())
            {
                Close_Row_Plot(row);
                Rows.Remove(row);
            }
            // Re-order to catalog order and add the new ones.
            var ordered = Measurement_Catalog.All.Where(i => wanted.Contains(i.ID)).ToList();
            for (int k = 0; k < ordered.Count; k++)
            {
                var existing = Rows.FirstOrDefault(r => r.Info.ID == ordered[k].ID);
                if (existing == null) Rows.Insert(k, new Measurement_Row(ordered[k]));
                else if (Rows.IndexOf(existing) != k) Rows.Move(Rows.IndexOf(existing), k);
            }
            Active_Rows = Rows.ToArray();
            Last_Selection = Rows.Select(r => r.Info.ID).ToArray();
            foreach (var kv in Measurement_Menu_Items) kv.Value.IsChecked = wanted.Contains(kv.Key);
            Fit_Height();
        }

        private void Fit_Height()
        {
            // Grow or shrink with the number of rows; the user can still resize afterwards.
            if (IsLoaded) SizeToContent = SizeToContent.Height;
        }

        private void Statistics_Table_Loaded(object sender, RoutedEventArgs e)
        {
            SizeToContent = SizeToContent.Height;
        }

        // ---------------------------------------------------------------- context menu

        private void Build_Measurement_Menu()
        {
            Measurements_Menu.Items.Clear();
            foreach (Measurement_Group group in new[] { Measurement_Group.Horizontal, Measurement_Group.Vertical })
            {
                var sub = new MenuItem { Header = group == Measurement_Group.Horizontal ? "Horizontal (timing)" : "Vertical (amplitude)" };
                foreach (var info in Measurement_Catalog.All.Where(i => i.Group == group))
                {
                    var item = new MenuItem { Header = info.Name, IsCheckable = true, StaysOpenOnClick = true, ToolTip = info.Description, Tag = info.ID };
                    item.Click += Measurement_Menu_Item_Click;
                    Measurement_Menu_Items[info.ID] = item;
                    sub.Items.Add(item);
                }
                Measurements_Menu.Items.Add(sub);
            }
            Measurements_Menu.Items.Add(new Separator());
            var defaults = new MenuItem { Header = "Default set" };
            defaults.Click += (s, e) => Set_Selection(Measurement_Catalog.Default_Selection);
            Measurements_Menu.Items.Add(defaults);
            var all = new MenuItem { Header = "All" };
            all.Click += (s, e) => Set_Selection(Measurement_Catalog.All.Select(i => i.ID));
            Measurements_Menu.Items.Add(all);

            Build_Settings_Menu();
        }

        private void Measurement_Menu_Item_Click(object sender, RoutedEventArgs e)
        {
            var item = (MenuItem)sender;
            var id = (Measurement_ID)item.Tag;
            var selection = Rows.Select(r => r.Info.ID).ToList();
            if (item.IsChecked) { if (!selection.Contains(id)) selection.Add(id); }
            else selection.Remove(id);
            Set_Selection(selection);
        }

        private void Build_Settings_Menu()
        {
            Settings_Menu.Items.Clear();

            var levels = new MenuItem { Header = "Reference levels (low / mid / high)" };
            foreach (var (lo, mid, hi) in new[] { (10.0, 50.0, 90.0), (20.0, 50.0, 80.0) })
            {
                var item = new MenuItem { Header = $"{lo:0}% / {mid:0}% / {hi:0}%", IsCheckable = true };
                item.IsChecked = Settings_Snapshot.Low_Percent == lo && Settings_Snapshot.High_Percent == hi;
                item.Click += (s, e) => Change_Settings(x => { x.Low_Percent = lo; x.Mid_Percent = mid; x.High_Percent = hi; });
                levels.Items.Add(item);
            }
            Settings_Menu.Items.Add(levels);

            var hysteresis = new MenuItem { Header = "Edge hysteresis" };
            foreach (double h in new[] { 0.0, 2.0, 5.0, 10.0, 20.0, 30.0 })
            {
                var item = new MenuItem { Header = h == 0 ? "Off" : $"{h:0}% of amplitude", IsCheckable = true, IsChecked = Settings_Snapshot.Hysteresis_Percent == h };
                item.Click += (s, e) => Change_Settings(x => x.Hysteresis_Percent = h);
                hysteresis.Items.Add(item);
            }
            Settings_Menu.Items.Add(hysteresis);

            var topbase = new MenuItem { Header = "Top / Base" };
            foreach (var (method, name) in new[] { (Top_Base_Method.Histogram, "Histogram (scope style)"), (Top_Base_Method.Min_Max, "Maximum / Minimum") })
            {
                var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = Settings_Snapshot.Top_Base == method };
                item.Click += (s, e) => Change_Settings(x => x.Top_Base = method);
                topbase.Items.Add(item);
            }
            Settings_Menu.Items.Add(topbase);

            var stats = new MenuItem { Header = "Statistics of timing measurements" };
            foreach (var (per_cycle, name) in new[] { (false, "One value per waveform"), (true, "Every cycle in the waveform (scope style)") })
            {
                var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = Settings_Snapshot.Statistics_Per_Cycle == per_cycle };
                item.Click += (s, e) => Change_Settings(x => x.Statistics_Per_Cycle = per_cycle);
                stats.Items.Add(item);
            }
            Settings_Menu.Items.Add(stats);
        }

        private void Change_Settings(Action<Measurement_Settings> change)
        {
            var s = Settings_Snapshot.Clone();
            change(s);
            Settings_Snapshot = s;
            Last_Settings = s.Clone();
            Build_Settings_Menu();
            Reset_All(); // old and new values aren't comparable
        }

        // ---------------------------------------------------------------- row buttons

        private static Measurement_Row Row_Of(object sender) => (sender as FrameworkElement)?.DataContext as Measurement_Row;

        private void All_Measurement_Reset_Click(object sender, RoutedEventArgs e) => Reset_All();

        private void Measurement_Reset_Click(object sender, RoutedEventArgs e)
        {
            var row = Row_Of(sender);
            if (row != null) Reset_Row(row);
        }

        private void Reset_All()
        {
            foreach (var row in Rows) Reset_Row(row);
        }

        private void Reset_Row(Measurement_Row row)
        {
            lock (row.Lock)
            {
                row.Values.Clear();
                row.Date_Times.Clear();
                row.Stats.Reset();
                row.Clear_Display();
                if (row.Plot_Window != null)
                {
                    try { row.Plot_Window.Measurement_Plot_Reset_Request = true; } catch (Exception) { }
                }
            }
        }

        private void Measurement_Save_Click(object sender, RoutedEventArgs e)
        {
            var row = Row_Of(sender);
            if (row == null) return;
            double[] values, times;
            lock (row.Lock) { values = row.Values.ToArray(); times = row.Date_Times.ToArray(); }
            if (values.Length == 0) return;

            string unit = row.Info.Unit(YAxis_Units).Replace("/", "_per_").Replace("%", "pct");
            string name = new string(row.Info.Name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
            try
            {
                var dialog = new SaveFileDialog
                {
                    FileName = name + (unit.Length > 0 ? "_" + unit : "") + "_Data_" + DateTime.Now.ToString("yyyy-MM-dd h-mm-ss tt", CultureInfo.InvariantCulture) + ".txt",
                    OverwritePrompt = false,
                    Filter = "Normal text Files (*.txt)|*.txt|All files (*.*)|*.*"
                };
                if (dialog.ShowDialog() is true)
                {
                    using (TextWriter writer = new StreamWriter(dialog.FileName, false))
                    {
                        int n = Math.Min(values.Length, times.Length);
                        for (int i = 0; i < n; i++)
                        {
                            writer.WriteLine(DateTime.FromOADate(times[i]).ToString("yyyy-MM-dd h:mm:ss.fff tt", CultureInfo.InvariantCulture) + "," + values[i].ToString("R", CultureInfo.InvariantCulture));
                        }
                    }
                }
            }
            catch (Exception) { }
        }

        private void Measurement_Plot_Click(object sender, RoutedEventArgs e)
        {
            var row = Row_Of(sender);
            if (row == null) return;
            string unit = row.Info.Unit(YAxis_Units);
            Measurement_Plot_Window window;
            // Snapshot and hook up under one lock so no record lands between the history and the live queue.
            lock (row.Lock)
            {
                if (row.Plot_Window != null || row.Values.Count == 0) return;
                window = new Measurement_Plot_Window(row.Date_Times.ToArray(), row.Values.ToArray(), Short_Title + " " + row.Info.Name + (unit.Length > 0 ? " (" + unit + ")" : ""), unit, Statistics_Table_Owner_Color.ToString());
                row.Plot_Window = window;
            }
            window.Closed += (s, a) => { lock (row.Lock) { row.Plot_Window = null; } };
            window.Show();
        }

        private void Close_Row_Plot(Measurement_Row row)
        {
            Measurement_Plot_Window w;
            lock (row.Lock) { w = row.Plot_Window; row.Plot_Window = null; }
            if (w != null) { try { w.Close(); } catch (Exception) { } }
        }

        public void Close_Graph_Panel()
        {
            foreach (var row in Rows.ToList()) Close_Row_Plot(row);
        }
    }
}
