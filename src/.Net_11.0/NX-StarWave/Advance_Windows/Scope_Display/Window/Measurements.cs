using Auto_Measurements;
using MahApps.Metro.Controls;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Scope_Display
{
    public partial class Scope_Display_Window : MetroWindow
    {
        private readonly Measurement_Settings Measure_Settings = new Measurement_Settings();

        /// <summary>Runs every enabled parameter whose source got a new waveform (one analyzer per waveform).</summary>
        private void Measure(int mask)
        {
            var analyzers = new Waveform_Analyzer[Scope_State.Inputs];
            foreach (var p in Parameters)
            {
                if (!p.Settings.Enabled) continue;
                int c = p.Settings.Source;
                if (c < 0 || c >= Scope_State.Inputs || (mask & (1 << c)) == 0) continue;
                var d = State.Latest[c];
                if (d == null) continue;
                analyzers[c] ??= new Waveform_Analyzer(d.X_Data, d.Y_Data, Scope_State.Points(d), Measure_Settings);
                Measurement_Result r;
                try { r = analyzers[c].Measure(p.Settings.Measurement); }
                catch (System.Exception) { r = Measurement_Result.Invalid; }
                p.Add(r, Units_Of(c));
            }
        }

        internal void Refresh_Parameter_Headers()
        {
            foreach (var p in Parameters)
            {
                var info = Measurement_Catalog.Get(p.Settings.Measurement);
                p.Header = "P" + (p.Index + 1) + ":" + (p.Settings.Enabled ? info.Short_Name.ToLowerInvariant() + "(C" + (p.Settings.Source + 1) + ")" : " off");
                p.Color = Scope_Grid_View.Brush_Of(p.Settings.Enabled ? State.Channels[p.Settings.Source].Color : "#FF6A7078");
            }
        }

        private void Parameter_Header_Click(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Parameter_Column p)
            {
                var menu = new ContextMenu();
                Fill_Parameter_Menu(menu, p);
                menu.PlacementTarget = (UIElement)sender;
                menu.IsOpen = true;
            }
        }

        /// <summary>Source, measurement and on/off for one parameter column (used by the header click and the Measure menu).</summary>
        private void Fill_Parameter_Menu(ItemsControl menu, Parameter_Column p)
        {
            Add(menu, "On", () => Change_Parameter(p, s => s.Enabled = !s.Enabled), p.Settings.Enabled);
            var source = new MenuItem { Header = "Source" };
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                int ch = c;
                var item = Add(source, "C" + (c + 1) + "  " + State.Channels[c].Name, () => Change_Parameter(p, s => { s.Source = ch; s.Enabled = true; }), p.Settings.Source == c);
                item.Icon = Swatch(State.Channels[c].Color);
            }
            menu.Items.Add(source);
            foreach (Measurement_Group group in new[] { Measurement_Group.Horizontal, Measurement_Group.Vertical })
            {
                var sub = new MenuItem { Header = group == Measurement_Group.Horizontal ? "Horizontal (timing)" : "Vertical (amplitude)" };
                foreach (var info in Measurement_Catalog.All.Where(i => i.Group == group))
                {
                    var id = info.ID;
                    var item = Add(sub, info.Name, () => Change_Parameter(p, s => { s.Measurement = id; s.Enabled = true; }), p.Settings.Measurement == id);
                    item.ToolTip = info.Description;
                }
                menu.Items.Add(sub);
            }
        }

        private void Change_Parameter(Parameter_Column p, System.Action<Parameter_Settings> change)
        {
            change(p.Settings);
            p.Clear();
            Refresh_Parameter_Headers();
        }

        private void Reset_Parameters_To_Default()
        {
            Parameters.Clear();
            var defaults = Scope_Defaults.Parameters();
            for (int i = 0; i < defaults.Count; i++) Parameters.Add(new Parameter_Column(i, defaults[i]));
            Refresh_Parameter_Headers();
        }
    }
}
