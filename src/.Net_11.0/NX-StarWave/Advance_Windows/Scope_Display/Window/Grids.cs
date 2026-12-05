using AvalonDock.Layout;
using MahApps.Metro.Controls;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Scope_Display
{
    public partial class Scope_Display_Window : MetroWindow
    {
        private readonly Dictionary<int, (LayoutDocument Doc, Scope_Grid_View View)> Grids = new Dictionary<int, (LayoutDocument, Scope_Grid_View)>();
        private Scope_Grid_View Active_Grid_;
        private bool Rebuilding;

        internal IEnumerable<Scope_Grid_View> Grid_Views => Grids.Values.Select(g => g.View);

        internal Scope_Grid_View Active_Grid
        {
            get
            {
                if (Active_Grid_ != null && Grids.ContainsKey(Active_Grid_.Settings.Id)) return Active_Grid_;
                Active_Grid_ = Grid_Views.FirstOrDefault();
                return Active_Grid_;
            }
        }

        private void Set_Active_Grid(Scope_Grid_View g)
        {
            if (Active_Grid_ == g) return;
            Active_Grid_ = g;
            Refresh_Timebase_Box();
        }

        private int Next_Grid_Id() => Grids.Count == 0 ? 1 : Grids.Keys.Max() + 1;

        /// <summary>Creates a dock document holding a new grid (does not place it in the layout).</summary>
        private LayoutDocument Create_Grid_Document(Grid_Settings settings)
        {
            var doc = new LayoutDocument { CanClose = true, CanFloat = true };
            Attach_Grid(doc, settings);
            return doc;
        }

        /// <summary>
        /// Creates a grid view for a dock document (new, or one recreated by a layout load) and tracks it. During a
        /// layout load the view must be handed back through the callback's e.Content instead (set_Content = false):
        /// AvalonDock closes a recreated document whose model already has content but whose e.Content is empty.
        /// </summary>
        private Scope_Grid_View Attach_Grid(LayoutDocument doc, Grid_Settings settings, bool set_Content = true)
        {
            var view = new Scope_Grid_View(State, settings);
            view.View_Changed += g => { Set_Active_Grid(g); Refresh_Timebase_Box(); };
            view.ContextMenu = new ContextMenu();
            view.ContextMenu.Items.Add(new MenuItem { Header = "..." }); // replaced when it opens
            view.ContextMenuOpening += (s, e) => Build_Grid_Menu(view);

            doc.Title = settings.Title;
            doc.ContentId = "Grid_" + settings.Id;
            if (set_Content) doc.Content = view;
            doc.Closed += (s, e) =>
            {
                if (Rebuilding) return;
                Grids.Remove(settings.Id);
                Refresh_Timebase_Box();
            };
            Grids[settings.Id] = (doc, view);
            return view;
        }

        /// <summary>Adds a grid next to the existing ones (new tab in the first document pane).</summary>
        internal void Add_Grid(bool[] channels = null, string title = null)
        {
            int id = Next_Grid_Id();
            var settings = new Grid_Settings { Id = id, Title = title ?? "Grid " + id, Channels = channels ?? new[] { true, true, true, true } };
            var doc = Create_Grid_Document(settings);
            var pane = Dock.Layout.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault();
            if (pane == null)
            {
                pane = new LayoutDocumentPane();
                var group = new LayoutDocumentPaneGroup();
                group.Children.Add(pane);
                Dock.Layout.RootPanel.Children.Insert(0, group);
            }
            pane.Children.Add(doc);
            doc.IsActive = true;
        }

        /// <summary>Replaces all grids with one of the WaveRunner-like arrangements.</summary>
        internal void Apply_Preset(Grid_Preset preset)
        {
            Rebuilding = true;
            try
            {
                foreach (var g in Grids.Values.ToList())
                {
                    g.Doc.Close();
                }
                Grids.Clear();
                Active_Grid_ = null;

                var root = Dock.Layout.RootPanel;
                foreach (var old in root.Children.Where(c => c is LayoutDocumentPaneGroup || c is LayoutDocumentPane).ToList())
                    root.RemoveChild(old);

                bool[] Only(params int[] ch) { var b = new bool[4]; foreach (int c in ch) b[c] = true; return b; }
                LayoutDocumentPane Pane(params (bool[] ch, string title)[] grids)
                {
                    var p = new LayoutDocumentPane();
                    foreach (var (ch, title) in grids)
                    {
                        int id = Next_Grid_Id();
                        p.Children.Add(Create_Grid_Document(new Grid_Settings { Id = id, Title = title, Channels = ch }));
                    }
                    return p;
                }

                LayoutDocumentPaneGroup group;
                switch (preset)
                {
                    case Grid_Preset.Dual:
                        group = new LayoutDocumentPaneGroup { Orientation = Orientation.Vertical };
                        group.Children.Add(Pane((Only(0, 1), "C1 + C2")));
                        group.Children.Add(Pane((Only(2, 3), "C3 + C4")));
                        break;
                    case Grid_Preset.Quad:
                        group = new LayoutDocumentPaneGroup { Orientation = Orientation.Vertical };
                        var top = new LayoutDocumentPaneGroup { Orientation = Orientation.Horizontal };
                        top.Children.Add(Pane((Only(0), "C1")));
                        top.Children.Add(Pane((Only(1), "C2")));
                        var bottom = new LayoutDocumentPaneGroup { Orientation = Orientation.Horizontal };
                        bottom.Children.Add(Pane((Only(2), "C3")));
                        bottom.Children.Add(Pane((Only(3), "C4")));
                        group.Children.Add(top);
                        group.Children.Add(bottom);
                        break;
                    case Grid_Preset.Tabs:
                        group = new LayoutDocumentPaneGroup();
                        group.Children.Add(Pane((Only(0, 1, 2, 3), "All"), (Only(0), "C1"), (Only(1), "C2"), (Only(2), "C3"), (Only(3), "C4")));
                        break;
                    default:
                        group = new LayoutDocumentPaneGroup();
                        group.Children.Add(Pane((Only(0, 1, 2, 3), "Grid 1")));
                        break;
                }
                root.Children.Insert(0, group);
            }
            finally
            {
                Rebuilding = false;
            }
            var first = Grids.Values.FirstOrDefault();
            if (first.Doc != null) first.Doc.IsActive = true;
            Refresh_Timebase_Box();
        }

        internal void Redraw_Grids(int channel_Mask)
        {
            foreach (var g in Grid_Views)
            {
                bool shows = false;
                for (int c = 0; c < Scope_State.Inputs; c++)
                    if ((channel_Mask & (1 << c)) != 0 && g.Settings.Channels[c]) shows = true;
                if (shows) g.InvalidateVisual();
            }
            if (Active_Grid != null && Active_Grid.Is_Auto_Timebase) Refresh_Timebase_Box();
        }

        private void Build_Grid_Menu(Scope_Grid_View view)
        {
            var menu = view.ContextMenu;
            menu.Items.Clear();
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                int ch = c;
                var item = new MenuItem
                {
                    Header = "C" + (c + 1) + "  " + State.Channels[c].Name,
                    IsCheckable = true,
                    IsChecked = view.Settings.Channels[c],
                    Icon = Swatch(State.Channels[c].Color),
                };
                item.Click += (s, e) => { view.Settings.Channels[ch] = item.IsChecked; view.InvalidateVisual(); Refresh_Timebase_Box(); };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            Add(menu, "Whole record (auto timebase)", () => view.Auto_Timebase());
            Add(menu, "Zoom in (time/div down)", () => view.Zoom(-1, view.Center_Time));
            Add(menu, "Zoom out (time/div up)", () => view.Zoom(1, view.Center_Time));
            Add(menu, "Center on trigger (t = 0)", () =>
            {
                view.Settings.Time_Per_Div = view.Time_Per_Div;
                view.Settings.Center_Time = 0;
                view.InvalidateVisual();
                Refresh_Timebase_Box();
            });
            menu.Items.Add(new Separator());
            Add(menu, "New grid", () => Add_Grid());
            Add(menu, "Close this grid", () => { if (Grids.TryGetValue(view.Settings.Id, out var g)) g.Doc.Close(); });
        }

        internal static System.Windows.Shapes.Rectangle Swatch(string color) =>
            new System.Windows.Shapes.Rectangle { Width = 12, Height = 12, Fill = Scope_Grid_View.Brush_Of(color), Stroke = System.Windows.Media.Brushes.Black, StrokeThickness = 0.5 };

        private static MenuItem Add(ItemsControl parent, string header, System.Action action, bool? check = null)
        {
            var item = new MenuItem { Header = header };
            if (check.HasValue) { item.IsCheckable = true; item.IsChecked = check.Value; }
            item.Click += (s, e) => action();
            parent.Items.Add(item);
            return item;
        }
    }
}
