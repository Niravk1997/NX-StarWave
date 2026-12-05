using AvalonDock.Layout;
using AvalonDock.Layout.Serialization;
using MahApps.Metro.Controls;
using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace Scope_Display
{
    /// <summary>
    /// Layouts: AvalonDock's XML (where every grid and pane sits, floating windows included) plus the settings
    /// AvalonDock doesn't know about (inputs per grid, timebases, volts/div, measurements), in one JSON file.
    /// The last layout is saved on close and restored when the window opens.
    /// </summary>
    public partial class Scope_Display_Window : MetroWindow
    {
        private static string Last_Layout_Path =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NX-StarWave", "Scope_Display_Layout.json");

        private const string Layout_Filter = "Scope display layout (*.scopelayout)|*.scopelayout|All files (*.*)|*.*";

        private void Window_Loaded_Layout()
        {
            if (!Load_Last_Layout()) Apply_Defaults();
            Refresh_Descriptors();
        }

        private Scope_Layout_File Capture_Layout()
        {
            var file = new Scope_Layout_File
            {
                Grid_Style = State.Grid_Style,
                Interpolation = State.Interpolation,
                Trace_Thickness = State.Trace_Thickness,
            };
            using (var writer = new StringWriter())
            {
                new XmlLayoutSerializer(Dock).Serialize(writer);
                file.Dock_Layout_Xml = writer.ToString();
            }
            file.Channels.AddRange(State.Channels.Select(c => new Channel_Settings
            {
                Name = c.Name, Color = c.Color, Visible = c.Visible, Volts_Per_Div = c.Volts_Per_Div, Offset = c.Offset, Auto_Pending = c.Auto_Pending,
            }));
            file.Grids.AddRange(Grids.Values.Select(g => g.View.Settings));
            file.Parameters.AddRange(Parameters.Select(p => p.Settings));
            return file;
        }

        /// <summary>Applies a saved layout. Input names and colors stay as the node sets them.</summary>
        private void Apply_Layout(Scope_Layout_File file)
        {
            State.Grid_Style = file.Grid_Style;
            State.Interpolation = file.Interpolation;
            State.Trace_Thickness = file.Trace_Thickness > 0 ? file.Trace_Thickness : 1.2;
            for (int c = 0; c < Math.Min(file.Channels.Count, Scope_State.Inputs); c++)
            {
                var src = file.Channels[c];
                var ch = State.Channels[c];
                ch.Visible = src.Visible;
                if (src.Volts_Per_Div > 0) ch.Volts_Per_Div = src.Volts_Per_Div;
                ch.Offset = double.IsNaN(src.Offset) ? 0 : src.Offset;
                ch.Auto_Pending = src.Auto_Pending;
            }

            Parameters.Clear();
            var parameters = file.Parameters.Count > 0 ? file.Parameters : Scope_Defaults.Parameters();
            for (int i = 0; i < parameters.Count; i++)
            {
                parameters[i].Source = Math.Max(0, Math.Min(Scope_State.Inputs - 1, parameters[i].Source));
                Parameters.Add(new Parameter_Column(i, parameters[i]));
            }
            Refresh_Parameter_Headers();

            var grid_Settings = new Dictionary<int, Grid_Settings>();
            foreach (var g in file.Grids)
            {
                if (g.Channels == null || g.Channels.Length != Scope_State.Inputs) g.Channels = new[] { true, true, true, true };
                grid_Settings[g.Id] = g;
            }

            Rebuilding = true;
            try
            {
                Grids.Clear();
                Active_Grid_ = null;
                // Release the table and boxes from the old panes so the new ones can host them.
                foreach (var a in Dock.Layout.Descendents().OfType<LayoutAnchorable>().Concat(Dock.Layout.Hidden).ToList())
                    if (a.Content == Measurements_View || a.Content == Descriptors_View) a.Content = null;
                var serializer = new XmlLayoutSerializer(Dock);
                serializer.LayoutSerializationCallback += (s, e) =>
                {
                    string id = e.Model.ContentId ?? "";
                    if (id == "Measurements") e.Content = Measurements_View;
                    else if (id == "Descriptors") e.Content = Descriptors_View;
                    else if (id.StartsWith("Grid_", StringComparison.Ordinal) && int.TryParse(id.Substring(5), out int gid)
                             && grid_Settings.TryGetValue(gid, out var gs) && e.Model is LayoutDocument doc)
                        e.Content = Attach_Grid(doc, gs, set_Content: false);
                    else e.Cancel = true;
                };
                using (var reader = new StringReader(file.Dock_Layout_Xml))
                    serializer.Deserialize(reader);

                // Forget grids whose document did not make it into the loaded layout.
                var live = new HashSet<LayoutDocument>(Dock.Layout.Descendents().OfType<LayoutDocument>());
                foreach (int id in Grids.Where(g => !live.Contains(g.Value.Doc)).Select(g => g.Key).ToList())
                    Grids.Remove(id);
            }
            finally
            {
                Rebuilding = false;
                // Also runs if the XML was bad, so the table and boxes are never left without a pane.
                Reattach_Anchors();
            }
            if (Grids.Count == 0) Apply_Preset(Grid_Preset.Single);
            State.Touch();
            Refresh_Descriptors();
            Redraw_All();
        }

        /// <summary>After a layout load the anchorable models are new objects: find them again, or put them back.</summary>
        private void Reattach_Anchors()
        {
            var all = Dock.Layout.Descendents().OfType<LayoutAnchorable>().Concat(Dock.Layout.Hidden).ToList();
            Measurements_Anchor = all.FirstOrDefault(a => a.ContentId == "Measurements") ?? Restore_Anchor("Measurements", "Measurements", Measurements_View);
            Descriptors_Anchor = all.FirstOrDefault(a => a.ContentId == "Descriptors") ?? Restore_Anchor("Descriptors", "Channels / Timebase", Descriptors_View);
            if (Measurements_Anchor.Content == null) Measurements_Anchor.Content = Measurements_View;
            if (Descriptors_Anchor.Content == null) Descriptors_Anchor.Content = Descriptors_View;
        }

        private LayoutAnchorable Restore_Anchor(string id, string title, object content)
        {
            var a = new LayoutAnchorable { ContentId = id, Title = title, Content = content, CanClose = false, CanHide = true, CanAutoHide = true };
            a.AddToLayout(Dock, AnchorableShowStrategy.Bottom);
            return a;
        }

        private bool Load_Last_Layout()
        {
            try
            {
                if (!File.Exists(Last_Layout_Path)) return false;
                var file = JsonConvert.DeserializeObject<Scope_Layout_File>(File.ReadAllText(Last_Layout_Path));
                if (file?.Dock_Layout_Xml == null) return false;
                Apply_Layout(file);
                return Grids.Count > 0;
            }
            catch (Exception ex)
            {
                NX_StarWave.Misc.Crash_Log.Write("Scope display: last layout could not be restored", ex);
                return false;
            }
        }

        private void Save_Last_Layout()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Last_Layout_Path));
            File.WriteAllText(Last_Layout_Path, JsonConvert.SerializeObject(Capture_Layout(), Formatting.Indented));
        }

        private void Save_Layout_As()
        {
            var dialog = new SaveFileDialog { Filter = Layout_Filter, FileName = "Scope_Display.scopelayout" };
            if (dialog.ShowDialog(this) != true) return;
            try { File.WriteAllText(dialog.FileName, JsonConvert.SerializeObject(Capture_Layout(), Formatting.Indented)); }
            catch (Exception ex) { MessageBox.Show(this, "The layout could not be saved: " + ex.Message, "Scope Display", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void Load_Layout_From()
        {
            var dialog = new OpenFileDialog { Filter = Layout_Filter };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var file = JsonConvert.DeserializeObject<Scope_Layout_File>(File.ReadAllText(dialog.FileName));
                if (file?.Dock_Layout_Xml == null) throw new FormatException("This is not a scope display layout.");
                Apply_Layout(file);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The layout could not be loaded: " + ex.Message, "Scope Display", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Reset_All_Settings()
        {
            State.Grid_Style = Grid_Style.Dots;
            State.Interpolation = Trace_Interpolation.Sinc;
            State.Trace_Thickness = 1.2;
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                State.Channels[c].Visible = true;
                State.Channels[c].Offset = 0;
                State.Channels[c].Auto_Pending = true;
                if (State.Latest[c] != null) Auto_Scale(c);
            }
            if (!Measurements_Anchor.IsVisible) Measurements_Anchor.Show();
            if (!Descriptors_Anchor.IsVisible) Descriptors_Anchor.Show();
            Reset_Parameters_To_Default();
            Apply_Preset(Grid_Preset.Single);
            State.Touch();
            Refresh_Descriptors();
            Redraw_All();
        }
    }
}
