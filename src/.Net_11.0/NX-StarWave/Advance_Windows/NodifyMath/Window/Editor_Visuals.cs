using MahApps.Metro.Controls;
using Nodify;
using Nodify.Events;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace NodifyMath
{
    /// <summary>Picks the node-specific part of a math node's settings panel.</summary>
    public sealed class Settings_Template_Selector : DataTemplateSelector
    {
        public DataTemplate Value_Math { get; set; }
        public DataTemplate Shift { get; set; }
        public DataTemplate Expression { get; set; }

        /// <summary>
        /// Nodes without extra settings (Add, Subtract, ...) get an empty template. Returning null made WPF fall back to
        /// the node's own implicit DataTemplate, so the settings panel contained the whole node again, whose settings
        /// panel contained the node again... until the stack overflowed and the application closed.
        /// </summary>
        private static readonly DataTemplate Empty = Create_Empty();

        private static DataTemplate Create_Empty()
        {
            var t = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(System.Windows.Controls.Border)) };
            t.Seal();
            return t;
        }

        public override DataTemplate SelectTemplate(object item, DependencyObject container) => item switch
        {
            Value_Math_Node _ => Value_Math,
            Waveform_Shift_Node _ => Shift,
            Custom_Expression_Node _ => Expression,
            _ => Empty,
        };
    }

    public partial class NodifyMath_Window : MetroWindow
    {
        /// <summary>
        /// Canvas background: the chosen background color with a dot every 20 units and a faint line every 100,
        /// both in the grid color. The tile follows the editor's pan and zoom (ViewportTransform), so the grid
        /// moves with the nodes.
        /// </summary>
        private void Update_Editor_Background()
        {
            if (Nodify_Editor == null) return;
            const double Major = 100, Minor = 20, Dot = 1.6;
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(NodeEditor_Background, null, new RectangleGeometry(new Rect(0, 0, Major, Major))));

            var lines = new DrawingGroup { Opacity = 0.45 };
            lines.Children.Add(new GeometryDrawing(NodeEditor_Grid, null, Geometry.Parse($"M0,0 L0,{Major} 1,{Major} 1,1 {Major},1 {Major},0 Z")));
            group.Children.Add(lines);

            var dots = new GeometryGroup();
            for (double y = 0; y < Major; y += Minor)
                for (double x = 0; x < Major; x += Minor)
                    dots.Children.Add(new EllipseGeometry(new Point(x + 0.5, y + 0.5), Dot / 2, Dot / 2));
            group.Children.Add(new GeometryDrawing(NodeEditor_Grid, null, dots));
            group.Freeze();

            var brush = new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, Major, Major),
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, Major, Major),
            };
            BindingOperations.SetBinding(brush, Brush.TransformProperty, new Binding(nameof(NodifyEditor.ViewportTransform)) { Source = Nodify_Editor });
            Nodify_Editor.Background = brush;
        }

        //---------------------------------------------------------------- view menu and minimap

        private bool Show_Minimap_ = true;
        public bool Show_Minimap
        {
            get => Show_Minimap_;
            set { Show_Minimap_ = value; NotifyPropertyChanged(); }
        }

        private void Zoom_In_Click(object sender, RoutedEventArgs e) => Nodify_Editor.ZoomIn();
        private void Zoom_Out_Click(object sender, RoutedEventArgs e) => Nodify_Editor.ZoomOut();
        private void Zoom_Reset_Click(object sender, RoutedEventArgs e) => Nodify_Editor.ViewportZoom = 1;

        /// <summary>Mouse wheel over the minimap zooms the editor around that point.</summary>
        private void Minimap_Zoom(object sender, ZoomEventArgs e)
        {
            Nodify_Editor.ZoomAtPosition(e.Zoom, e.Location);
            e.Handled = true;
        }
    }
}
