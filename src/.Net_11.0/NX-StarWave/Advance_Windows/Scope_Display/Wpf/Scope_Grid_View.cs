using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Scope_Display
{
    /// <summary>
    /// One oscilloscope grid: 10 x 8 divisions on black, the traces of the inputs it shows, a ground marker per trace on
    /// the left edge, the trigger point (t = 0) on the top edge and a readout under the mouse.
    ///
    /// Mouse: wheel = time/div (1-2-5) around the pointer, drag = move in time, double-click = whole record.
    /// Drawn directly with a DrawingContext; traces are decimated to min/max per pixel column, or sin(x)/x
    /// interpolated when there are fewer samples than pixels.
    /// </summary>
    public sealed class Scope_Grid_View : FrameworkElement
    {
        private readonly Scope_State State;
        public Grid_Settings Settings { get; }

        /// <summary>Raised when this grid's time/div or position changes, or it gets the mouse (for the timebase box).</summary>
        public event Action<Scope_Grid_View> View_Changed;

        private const double Marker_Width = 16;

        public Scope_Grid_View(Scope_State state, Grid_Settings settings)
        {
            State = state;
            Settings = settings;
            Focusable = true;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            Cursor = Cursors.Cross;
        }

        // ---------------------------------------------------------------- horizontal view

        /// <summary>Time/div in use: the grid's own setting, or the whole record over 10 divisions.</summary>
        public double Time_Per_Div
        {
            get
            {
                if (Settings.Time_Per_Div > 0) return Settings.Time_Per_Div;
                var (a, b) = State.Record_Span(Settings.Channels);
                return b > a ? (b - a) / Scope_Math.Horizontal_Divisions : 1e-3;
            }
        }

        public double Center_Time
        {
            get
            {
                if (!double.IsNaN(Settings.Center_Time)) return Settings.Center_Time;
                var (a, b) = State.Record_Span(Settings.Channels);
                return b > a ? (a + b) / 2 : 0;
            }
        }

        public bool Is_Auto_Timebase => !(Settings.Time_Per_Div > 0) && double.IsNaN(Settings.Center_Time);

        public void Auto_Timebase()
        {
            Settings.Time_Per_Div = double.NaN;
            Settings.Center_Time = double.NaN;
            Changed();
        }

        public void Zoom(int direction, double around_Time = double.NaN)
        {
            double old_div = Time_Per_Div, center = Center_Time;
            double new_div = Scope_Math.Next_Step(old_div, direction);
            if (new_div == old_div) new_div = direction > 0 ? old_div * 2 : old_div / 2;
            if (!double.IsNaN(around_Time))
            {
                // Keep the time under the pointer where it is.
                center = around_Time - (around_Time - center) * new_div / old_div;
            }
            Settings.Time_Per_Div = new_div;
            Settings.Center_Time = center;
            Changed();
        }

        private void Changed()
        {
            InvalidateVisual();
            View_Changed?.Invoke(this);
        }

        // ---------------------------------------------------------------- geometry

        private Rect Plot_Rect => new Rect(Marker_Width, 1, Math.Max(10, ActualWidth - Marker_Width - 2), Math.Max(10, ActualHeight - 2));

        private double Time_To_X(Rect r, double t, double t0, double span) => r.Left + (t - t0) / span * r.Width;
        private double X_To_Time(Rect r, double x, double t0, double span) => t0 + (x - r.Left) / r.Width * span;

        private static double Div_To_Y(Rect r, double div) => r.Top + r.Height / 2 - div * r.Height / Scope_Math.Vertical_Divisions;

        // ---------------------------------------------------------------- brushes

        private static readonly Dictionary<string, Brush> Brush_Cache = new Dictionary<string, Brush>();
        internal static Brush Brush_Of(string hex)
        {
            if (string.IsNullOrEmpty(hex)) hex = "#FFFFFFFF";
            lock (Brush_Cache)
            {
                if (Brush_Cache.TryGetValue(hex, out var b)) return b;
                try { b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
                catch (Exception) { b = new SolidColorBrush(Colors.White); }
                b.Freeze();
                Brush_Cache[hex] = b;
                return b;
            }
        }

        private static Pen Frozen_Pen(Brush b, double thickness, DashStyle dash = null)
        {
            var p = new Pen(b, thickness);
            if (dash != null) p.DashStyle = dash;
            p.Freeze();
            return p;
        }

        private static readonly Brush Grid_Brush = Frozen(new SolidColorBrush(Color.FromRgb(0x58, 0x58, 0x58)));
        private static readonly Brush Axis_Brush = Frozen(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)));
        private static readonly Brush Readout_Back = Frozen(new SolidColorBrush(Color.FromArgb(0xC8, 0x10, 0x10, 0x10)));
        private static readonly Brush Trigger_Brush = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0x1F)));
        private static readonly Pen Dot_Pen = Frozen_Pen(Grid_Brush, 1, new DashStyle(new double[] { 1, 4 }, 0));
        private static readonly Pen Line_Pen = Frozen_Pen(Grid_Brush, 1);
        private static readonly Pen Axis_Pen = Frozen_Pen(Axis_Brush, 1);
        private static readonly Pen Frame_Pen = Frozen_Pen(Axis_Brush, 1);
        private static readonly Pen Cursor_Pen = Frozen_Pen(Brushes.White, 1, new DashStyle(new double[] { 3, 3 }, 0));

        private static Brush Frozen(Brush b) { b.Freeze(); return b; }

        // ---------------------------------------------------------------- rendering

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Rect r = Plot_Rect;
            Draw_Grid(dc, r);

            double tdiv = Time_Per_Div, center = Center_Time;
            double span = tdiv * Scope_Math.Horizontal_Divisions;
            double t0 = center - span / 2;

            dc.PushClip(new RectangleGeometry(r));
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                if (!Settings.Channels[c] || !State.Channels[c].Visible) continue;
                Draw_Trace(dc, r, c, t0, span);
            }
            if (Mouse_X.HasValue) Draw_Readout(dc, r, t0, span);
            dc.Pop();

            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                if (!Settings.Channels[c] || !State.Channels[c].Visible || State.Latest[c] == null) continue;
                Draw_Ground_Marker(dc, r, c);
            }
            Draw_Trigger_Marker(dc, r, t0, span);
        }

        private void Draw_Grid(DrawingContext dc, Rect r)
        {
            var style = State.Grid_Style;
            if (style != Grid_Style.Off)
            {
                dc.DrawRectangle(null, Frame_Pen, r);
                if (style == Grid_Style.Dots || style == Grid_Style.Lines)
                {
                    var pen = style == Grid_Style.Dots ? Dot_Pen : Line_Pen;
                    for (int i = 1; i < Scope_Math.Horizontal_Divisions; i++)
                    {
                        if (i == Scope_Math.Horizontal_Divisions / 2) continue;
                        double x = Math.Round(r.Left + i * r.Width / Scope_Math.Horizontal_Divisions) + 0.5;
                        dc.DrawLine(pen, new Point(x, r.Top), new Point(x, r.Bottom));
                    }
                    for (int i = 1; i < Scope_Math.Vertical_Divisions; i++)
                    {
                        if (i == Scope_Math.Vertical_Divisions / 2) continue;
                        double y = Math.Round(r.Top + i * r.Height / Scope_Math.Vertical_Divisions) + 0.5;
                        dc.DrawLine(pen, new Point(r.Left, y), new Point(r.Right, y));
                    }
                }
                // Center axes with 5 minor ticks per division, like the scope graticule.
                double cx = Math.Round(r.Left + r.Width / 2) + 0.5, cy = Math.Round(r.Top + r.Height / 2) + 0.5;
                dc.DrawLine(Axis_Pen, new Point(cx, r.Top), new Point(cx, r.Bottom));
                dc.DrawLine(Axis_Pen, new Point(r.Left, cy), new Point(r.Right, cy));
                for (int i = 1; i < Scope_Math.Horizontal_Divisions * 5; i++)
                {
                    double x = Math.Round(r.Left + i * r.Width / (Scope_Math.Horizontal_Divisions * 5)) + 0.5;
                    double len = i % 5 == 0 ? 5 : 3;
                    dc.DrawLine(Axis_Pen, new Point(x, cy - len), new Point(x, cy + len));
                }
                for (int i = 1; i < Scope_Math.Vertical_Divisions * 5; i++)
                {
                    double y = Math.Round(r.Top + i * r.Height / (Scope_Math.Vertical_Divisions * 5)) + 0.5;
                    double len = i % 5 == 0 ? 5 : 3;
                    dc.DrawLine(Axis_Pen, new Point(cx - len, y), new Point(cx + len, y));
                }
            }
        }

        private void Draw_Trace(DrawingContext dc, Rect r, int c, double t0, double span)
        {
            var d = State.Latest[c];
            int n = Scope_State.Points(d);
            if (n == 0) return;
            var ch = State.Channels[c];
            if (!(ch.Volts_Per_Div > 0)) return;

            int columns = Math.Max(1, (int)Math.Round(r.Width * Pixels_Per_Dip));
            Trace_Decimator.Result? sinc = State.Interpolation == Trace_Interpolation.Sinc
                ? Trace_Decimator.Sinc(d.X_Data, d.Y_Data, n, t0, t0 + span, columns) : null;
            var res = sinc ?? Trace_Decimator.Decimate(d.X_Data, d.Y_Data, n, t0, t0 + span, columns);
            if (res.Count == 0) return;

            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                bool started = false;
                var pts = new List<Point>(res.Count);
                for (int i = 0; i < res.Count; i++)
                {
                    double x = Time_To_X(r, res.Times[i], t0, span);
                    double div = (res.Values[i] + ch.Offset) / ch.Volts_Per_Div;
                    // Clamp far off-screen points so huge values can't break the geometry.
                    div = Math.Max(-1000, Math.Min(1000, div));
                    var p = new Point(x, Div_To_Y(r, div));
                    if (!started) { g.BeginFigure(p, false, false); started = true; }
                    else pts.Add(p);
                }
                if (pts.Count > 0) g.PolyLineTo(pts, true, false);
            }
            geometry.Freeze();
            dc.DrawGeometry(null, Trace_Pen(ch.Color), geometry);
        }

        private readonly Dictionary<string, Pen> Pen_Cache = new Dictionary<string, Pen>();
        private double Pen_Thickness = -1;

        private Pen Trace_Pen(string color)
        {
            if (Pen_Thickness != State.Trace_Thickness) { Pen_Cache.Clear(); Pen_Thickness = State.Trace_Thickness; }
            if (Pen_Cache.TryGetValue(color, out var p)) return p;
            p = new Pen(Brush_Of(color), State.Trace_Thickness) { LineJoin = PenLineJoin.Round };
            p.Freeze();
            Pen_Cache[color] = p;
            return p;
        }

        private void Draw_Ground_Marker(DrawingContext dc, Rect r, int c)
        {
            var ch = State.Channels[c];
            if (!(ch.Volts_Per_Div > 0)) return;
            double y = Div_To_Y(r, ch.Offset / ch.Volts_Per_Div);
            Brush brush = Brush_Of(ch.Color);
            double h = 14;
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                if (y < r.Top + h / 2)
                {
                    // Off the top: arrow pointing up.
                    double cy = r.Top + 2;
                    g.BeginFigure(new Point(2, cy + h), true, true);
                    g.LineTo(new Point(Marker_Width / 2 + 1, cy), true, false);
                    g.LineTo(new Point(Marker_Width, cy + h), true, false);
                    y = cy + h * 0.65;
                }
                else if (y > r.Bottom - h / 2)
                {
                    double cy = r.Bottom - 2;
                    g.BeginFigure(new Point(2, cy - h), true, true);
                    g.LineTo(new Point(Marker_Width / 2 + 1, cy), true, false);
                    g.LineTo(new Point(Marker_Width, cy - h), true, false);
                    y = cy - h * 0.65;
                }
                else
                {
                    // Tab pointing at the zero level.
                    g.BeginFigure(new Point(0, y - h / 2), true, true);
                    g.LineTo(new Point(Marker_Width - 5, y - h / 2), true, false);
                    g.LineTo(new Point(Marker_Width, y), true, false);
                    g.LineTo(new Point(Marker_Width - 5, y + h / 2), true, false);
                    g.LineTo(new Point(0, y + h / 2), true, false);
                }
            }
            geo.Freeze();
            dc.DrawGeometry(brush, null, geo);
            var text = Text((c + 1).ToString(CultureInfo.InvariantCulture), 10, Brushes.Black, FontWeights.Bold);
            dc.DrawText(text, new Point(5 - text.Width / 2 + 1.5, y - text.Height / 2));
        }

        private void Draw_Trigger_Marker(DrawingContext dc, Rect r, double t0, double span)
        {
            // The trigger point is t = 0 in every record.
            if (0 < t0 || 0 > t0 + span) return;
            double x = Time_To_X(r, 0, t0, span);
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(x - 5, r.Top), true, true);
                g.LineTo(new Point(x + 5, r.Top), true, false);
                g.LineTo(new Point(x, r.Top + 7), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(Trigger_Brush, null, geo);
        }

        private void Draw_Readout(DrawingContext dc, Rect r, double t0, double span)
        {
            double mx = Mouse_X.Value;
            if (mx < r.Left || mx > r.Right) return;
            dc.DrawLine(Cursor_Pen, new Point(Math.Round(mx) + 0.5, r.Top), new Point(Math.Round(mx) + 0.5, r.Bottom));
            double t = X_To_Time(r, mx, t0, span);

            var lines = new List<FormattedText> { Text("t = " + Scope_Math.Format(t, "s", 5), 11, Brushes.White) };
            for (int c = 0; c < Scope_State.Inputs; c++)
            {
                if (!Settings.Channels[c] || !State.Channels[c].Visible) continue;
                var d = State.Latest[c];
                int n = Scope_State.Points(d);
                if (n == 0) continue;
                double v = Scope_Math.Value_At(d.X_Data, d.Y_Data, n, t);
                lines.Add(Text("C" + (c + 1) + " = " + Scope_Math.Format(v, Scope_Math.Units_From_Info(d.Channel_Info), 4), 11, Brush_Of(State.Channels[c].Color)));
            }
            double w = 0, h = 0;
            foreach (var l in lines) { w = Math.Max(w, l.Width); h += l.Height; }
            double bx = mx + 8;
            if (bx + w + 8 > r.Right) bx = mx - w - 16;
            double by = r.Top + 6;
            dc.DrawRoundedRectangle(Readout_Back, Frame_Pen, new Rect(bx, by, w + 8, h + 6), 3, 3);
            double yy = by + 3;
            foreach (var l in lines) { dc.DrawText(l, new Point(bx + 4, yy)); yy += l.Height; }
        }

        private double Pixels_Per_Dip => VisualTreeHelper.GetDpi(this).PixelsPerDip;

        private static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface Face_Bold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        private FormattedText Text(string s, double size, Brush brush, FontWeight? weight = null) =>
            new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, weight == FontWeights.Bold ? Face_Bold : Face, size, brush, Pixels_Per_Dip);

        // ---------------------------------------------------------------- mouse

        private double? Mouse_X;
        private Point? Drag_Start;
        private double Drag_Center;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.GetPosition(this);
            Mouse_X = p.X;
            if (Drag_Start.HasValue && e.LeftButton == MouseButtonState.Pressed)
            {
                Rect r = Plot_Rect;
                double span = Time_Per_Div * Scope_Math.Horizontal_Divisions;
                double dt = (p.X - Drag_Start.Value.X) / r.Width * span;
                if (!(Settings.Time_Per_Div > 0)) Settings.Time_Per_Div = Time_Per_Div;
                Settings.Center_Time = Drag_Center - dt;
                Changed();
                return;
            }
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            Mouse_X = null;
            InvalidateVisual();
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            View_Changed?.Invoke(this);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            if (e.ClickCount == 2)
            {
                Auto_Timebase();
                e.Handled = true;
                return;
            }
            Drag_Start = e.GetPosition(this);
            Drag_Center = Center_Time;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            Drag_Start = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Rect r = Plot_Rect;
            double span = Time_Per_Div * Scope_Math.Horizontal_Divisions;
            double t = X_To_Time(r, e.GetPosition(this).X, Center_Time - span / 2, span);
            Zoom(e.Delta > 0 ? -1 : 1, t);
            e.Handled = true;
        }
    }
}
