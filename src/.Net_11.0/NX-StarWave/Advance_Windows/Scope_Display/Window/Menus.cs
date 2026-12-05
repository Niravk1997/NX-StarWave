using MahApps.Metro.Controls;
using Microsoft.Win32;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Scope_Display
{
    public partial class Scope_Display_Window : MetroWindow
    {
        // Menus are rebuilt every time they open, so check marks always match the current state.

        private void File_Menu_Opened(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource != File_Menu) return;
            File_Menu.Items.Clear();
            Add(File_Menu, "Save layout...", Save_Layout_As);
            Add(File_Menu, "Load layout...", Load_Layout_From);
            Add(File_Menu, "Reset layout", () => { Reset_All_Settings(); });
            File_Menu.Items.Add(new Separator());
            Add(File_Menu, "Save screen image...", Save_Screen_Image);
            File_Menu.Items.Add(new Separator());
            Add(File_Menu, "Close", Close);
        }

        private void Display_Menu_Opened(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource != Display_Menu) return;
            Display_Menu.Items.Clear();
            Add(Display_Menu, "New grid", () => Add_Grid());
            var arrange = new MenuItem { Header = "Arrange grids" };
            Add(arrange, "Single (all inputs on one grid)", () => Apply_Preset(Grid_Preset.Single));
            Add(arrange, "Dual (C1+C2 above C3+C4)", () => Apply_Preset(Grid_Preset.Dual));
            Add(arrange, "Quad (one input per grid)", () => Apply_Preset(Grid_Preset.Quad));
            Add(arrange, "Tabs (all + one tab per input)", () => Apply_Preset(Grid_Preset.Tabs));
            Display_Menu.Items.Add(arrange);
            Display_Menu.Items.Add(new Separator());

            var style = new MenuItem { Header = "Graticule" };
            foreach (Grid_Style g in Enum.GetValues(typeof(Grid_Style)))
            {
                var gs = g;
                Add(style, g.ToString().Replace('_', ' '), () => { State.Grid_Style = gs; Redraw_All(); }, State.Grid_Style == g);
            }
            Display_Menu.Items.Add(style);

            var interp = new MenuItem { Header = "Interpolation" };
            Add(interp, "Sin(x)/x (like the scope)", () => { State.Interpolation = Trace_Interpolation.Sinc; Redraw_All(); }, State.Interpolation == Trace_Interpolation.Sinc);
            Add(interp, "Linear", () => { State.Interpolation = Trace_Interpolation.Linear; Redraw_All(); }, State.Interpolation == Trace_Interpolation.Linear);
            Display_Menu.Items.Add(interp);

            var thick = new MenuItem { Header = "Trace width" };
            foreach (double t in new[] { 1.0, 1.2, 1.5, 2.0, 3.0 })
            {
                double tt = t;
                Add(thick, t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " px", () => { State.Trace_Thickness = tt; Redraw_All(); }, State.Trace_Thickness == t);
            }
            Display_Menu.Items.Add(thick);
            Display_Menu.Items.Add(new Separator());
            Add(Display_Menu, "Show measurements", () => Toggle_Anchor(Measurements_Anchor), Measurements_Anchor.IsVisible);
            Add(Display_Menu, "Show channel / timebase boxes", () => Toggle_Anchor(Descriptors_Anchor), Descriptors_Anchor.IsVisible);
        }

        private static void Toggle_Anchor(AvalonDock.Layout.LayoutAnchorable a)
        {
            if (a.IsVisible) a.Hide(); else a.Show();
        }

        private void Vertical_Menu_Opened(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource != Vertical_Menu) return;
            Vertical_Menu.Items.Clear();
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                var sub = new MenuItem { Header = "C" + (c + 1) + "  " + State.Channels[c].Name, Icon = Swatch(State.Channels[c].Color) };
                Fill_Channel_Menu(sub, c);
                Vertical_Menu.Items.Add(sub);
            }
            Vertical_Menu.Items.Add(new Separator());
            Add(Vertical_Menu, "Auto scale all inputs", () => { for (int c = 0; c < Scope_State.Inputs; c++) { State.Channels[c].Auto_Pending = true; if (State.Latest[c] != null) Auto_Scale(c); } Vertical_Changed(); });
        }

        private void Fill_Channel_Menu(ItemsControl menu, int c)
        {
            var ch = State.Channels[c];
            Add(menu, "Trace on", () => { ch.Visible = !ch.Visible; Vertical_Changed(); }, ch.Visible);
            Add(menu, "Auto scale", () => { ch.Auto_Pending = true; if (State.Latest[c] != null) Auto_Scale(c); Vertical_Changed(); });
            Add(menu, "Volts/div up", () => { ch.Volts_Per_Div = Scope_Math.Next_Step(ch.Volts_Per_Div, 1); Vertical_Changed(); });
            Add(menu, "Volts/div down", () => { ch.Volts_Per_Div = Scope_Math.Next_Step(ch.Volts_Per_Div, -1); Vertical_Changed(); });
            Add(menu, "Offset up 1 div", () => { ch.Offset += ch.Volts_Per_Div; Vertical_Changed(); });
            Add(menu, "Offset down 1 div", () => { ch.Offset -= ch.Volts_Per_Div; Vertical_Changed(); });
            Add(menu, "Zero offset", () => { ch.Offset = 0; Vertical_Changed(); });
        }

        private void Vertical_Changed()
        {
            State.Touch();
            Refresh_Descriptors();
            Refresh_Parameter_Headers();
            Redraw_All();
        }

        private void Timebase_Menu_Opened(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource != Timebase_Menu) return;
            Timebase_Menu.Items.Clear();
            Fill_Timebase_Menu(Timebase_Menu);
        }

        private void Fill_Timebase_Menu(ItemsControl menu)
        {
            var g = Active_Grid;
            Add(menu, "Whole record in every grid", () => { foreach (var v in Grid_Views) v.Auto_Timebase(); Refresh_Timebase_Box(); });
            if (g == null) return;
            menu.Items.Add(new Separator());
            Add(menu, "Active grid: " + g.Settings.Title, () => { }).IsEnabled = false;
            Add(menu, "Whole record", () => { g.Auto_Timebase(); Refresh_Timebase_Box(); });
            Add(menu, "Time/div up", () => { g.Zoom(1, g.Center_Time); Refresh_Timebase_Box(); });
            Add(menu, "Time/div down", () => { g.Zoom(-1, g.Center_Time); Refresh_Timebase_Box(); });
            Add(menu, "Center on trigger (t = 0)", () =>
            {
                g.Settings.Time_Per_Div = g.Time_Per_Div;
                g.Settings.Center_Time = 0;
                g.InvalidateVisual();
                Refresh_Timebase_Box();
            });
        }

        private void Measure_Menu_Opened(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource != Measure_Menu) return;
            Measure_Menu.Items.Clear();
            foreach (var p in Parameters)
            {
                var sub = new MenuItem { Header = p.Header };
                if (p.Settings.Enabled) sub.Icon = Swatch(State.Channels[p.Settings.Source].Color);
                Fill_Parameter_Menu(sub, p);
                Measure_Menu.Items.Add(sub);
            }
            Measure_Menu.Items.Add(new Separator());
            Add(Measure_Menu, "Clear sweeps (reset statistics)", Clear_Sweeps);
            Add(Measure_Menu, "Default measurements", Reset_Parameters_To_Default);
            var levels = new MenuItem { Header = "Reference levels" };
            Add(levels, "10% / 50% / 90%", () => { Measure_Settings.Low_Percent = 10; Measure_Settings.High_Percent = 90; Clear_Sweeps(); }, Measure_Settings.Low_Percent == 10);
            Add(levels, "20% / 50% / 80%", () => { Measure_Settings.Low_Percent = 20; Measure_Settings.High_Percent = 80; Clear_Sweeps(); }, Measure_Settings.Low_Percent == 20);
            Measure_Menu.Items.Add(levels);
            var hyst = new MenuItem { Header = "Edge hysteresis" };
            foreach (double h in new[] { 0.0, 5.0, 10.0, 20.0, 30.0 })
            {
                double hh = h;
                Add(hyst, h == 0 ? "Off" : h.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "% of amplitude", () => { Measure_Settings.Hysteresis_Percent = hh; Clear_Sweeps(); }, Measure_Settings.Hysteresis_Percent == h);
            }
            Measure_Menu.Items.Add(hyst);
        }

        private void Redraw_All()
        {
            foreach (var g in Grid_Views) g.InvalidateVisual();
        }

        // ---------------------------------------------------------------- descriptor boxes

        private void Channel_Box_Click(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Channel_Descriptor box)
            {
                var menu = new ContextMenu();
                Fill_Channel_Menu(menu, box.Index);
                Show_Menu(menu, (FrameworkElement)sender);
            }
        }

        /// <summary>Wheel over a channel box works like the scope's knobs: volts/div, or offset with Ctrl.</summary>
        private void Channel_Box_Wheel(object sender, MouseWheelEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is Channel_Descriptor box)) return;
            var ch = State.Channels[box.Index];
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
                ch.Offset += (e.Delta > 0 ? 0.2 : -0.2) * ch.Volts_Per_Div;
            else
                ch.Volts_Per_Div = Scope_Math.Next_Step(ch.Volts_Per_Div, e.Delta > 0 ? -1 : 1);
            ch.Auto_Pending = false;
            Vertical_Changed();
            e.Handled = true;
        }

        private void Timebase_Box_Click(object sender, MouseButtonEventArgs e)
        {
            var menu = new ContextMenu();
            Fill_Timebase_Menu(menu);
            Show_Menu(menu, (FrameworkElement)sender);
        }

        private void Timebase_Box_Wheel(object sender, MouseWheelEventArgs e)
        {
            var g = Active_Grid;
            if (g == null) return;
            g.Zoom(e.Delta > 0 ? -1 : 1, g.Center_Time);
            Refresh_Timebase_Box();
            e.Handled = true;
        }

        /// <summary>Opens a menu under an element. Attached as its ContextMenu so it uses this window's (dark) theme.</summary>
        private static void Show_Menu(ContextMenu menu, FrameworkElement owner)
        {
            owner.ContextMenu = menu;
            menu.Closed += (s, e) => { if (owner.ContextMenu == menu) owner.ContextMenu = null; };
            menu.PlacementTarget = owner;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        // ---------------------------------------------------------------- screen image

        private void Save_Screen_Image()
        {
            try
            {
                var target = (FrameworkElement)Content;
                var dpi = VisualTreeHelper.GetDpi(target);
                var bmp = new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(target.ActualHeight * dpi.DpiScaleY),
                                                 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
                bmp.Render(target);
                var dialog = new SaveFileDialog
                {
                    FileName = "Scope_Display_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + ".png",
                    Filter = "PNG image (*.png)|*.png",
                };
                if (dialog.ShowDialog(this) != true) return;
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using (var fs = File.Create(dialog.FileName)) enc.Save(fs);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The image could not be saved: " + ex.Message, "Scope Display", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
