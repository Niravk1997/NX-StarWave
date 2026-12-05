using MahApps.Metro.Controls;
using Nodify;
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

        public override DataTemplate SelectTemplate(object item, DependencyObject container) => item switch
        {
            Value_Math_Node _ => Value_Math,
            Waveform_Shift_Node _ => Shift,
            Custom_Expression_Node _ => Expression,
            _ => null,
        };
    }

    public partial class NodifyMath_Window : MetroWindow
    {
        /// <summary>
        /// Canvas background: the chosen background color with grid lines in the grid color. The tile follows the
        /// editor's pan and zoom (ViewportTransform), so the grid moves with the nodes.
        /// </summary>
        private void Update_Editor_Background()
        {
            if (Nodify_Editor == null) return;
            const double Cell = 30;
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(NodeEditor_Background, null, new RectangleGeometry(new Rect(0, 0, Cell, Cell))));
            group.Children.Add(new GeometryDrawing(NodeEditor_Grid, null, Geometry.Parse($"M0,0 L0,{Cell} 1,{Cell} 1,1 {Cell},1 {Cell},0 Z")));
            var brush = new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, Cell, Cell),
            };
            BindingOperations.SetBinding(brush, Brush.TransformProperty, new Binding(nameof(NodifyEditor.ViewportTransform)) { Source = Nodify_Editor });
            Nodify_Editor.Background = brush;
        }
    }
}
