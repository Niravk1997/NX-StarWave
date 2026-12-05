using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace NodifyMath
{
    /// <summary>"#AARRGGBB" / "#RRGGBB" / color name to a frozen, cached brush.</summary>
    public sealed class Hex_To_Brush_Converter : IValueConverter
    {
        private static readonly ConcurrentDictionary<string, Brush> Cache = new ConcurrentDictionary<string, Brush>();

        /// <summary>Optional opacity (0..1) passed as the converter parameter.</summary>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var text = value as string;
            if (string.IsNullOrWhiteSpace(text)) return Brushes.Gray;
            string key = text + "|" + parameter;
            // Dragging a color picker produces a new color per mouse move; don't let the cache grow without limit.
            if (Cache.Count > 2048) Cache.Clear();
            return Cache.GetOrAdd(key, _ =>
            {
                try
                {
                    var color = (Color)ColorConverter.ConvertFromString(text);
                    if (parameter != null && double.TryParse(parameter.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var opacity))
                        color.A = (byte)Math.Round(color.A * opacity);
                    var brush = new SolidColorBrush(color);
                    brush.Freeze();
                    return brush;
                }
                catch (FormatException)
                {
                    return Brushes.Gray;
                }
            });
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Node status light, same colors as NodeMath.</summary>
    public sealed class Status_To_Brush_Converter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
        {
            Node_Status.Success => Brushes.LimeGreen,
            Node_Status.Warning => Brushes.Orange,
            Node_Status.Error => Brushes.Red,
            Node_Status.Data_Point_Total_Time_Mismatch => Brushes.Yellow,
            _ => Brushes.Black,
        };

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    public sealed class Status_To_Text_Converter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
        {
            Node_Status.Success => "OK",
            Node_Status.Warning => "Warning",
            Node_Status.Error => "Some results were NaN, infinite or out of range (replaced by 0)",
            Node_Status.Data_Point_Total_Time_Mismatch => "Inputs have different data points or total time",
            _ => "Math operation failed",
        };

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>bool to Visibility; parameter "Invert" flips it.</summary>
    public sealed class Bool_To_Visibility_Converter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool b = value is bool v && v;
            if ("Invert".Equals(parameter)) b = !b;
            return b ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Highlights a node button while its window is open.</summary>
    public sealed class Bool_To_Highlight_Converter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is bool b && b ? Brushes.LimeGreen : Brushes.Transparent;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Radio buttons bound to an int: checked when value == parameter.</summary>
    public sealed class Int_Equals_Converter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value != null && value.ToString() == parameter?.ToString();

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is bool b && b ? int.Parse(parameter.ToString(), CultureInfo.InvariantCulture) : Binding.DoNothing;
    }

    /// <summary>Visible when the node has at least N inputs (parameter = N).</summary>
    public sealed class Count_At_Least_Converter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is int n && n >= int.Parse(parameter.ToString(), CultureInfo.InvariantCulture) ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Visible when a count is zero (empty-canvas hint).</summary>
    public sealed class Count_Is_Zero_Converter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is int n && n == 0 ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Zoom factor to percent (1.25 to 125).</summary>
    public sealed class Percent_Converter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is double d ? d * 100 : 0.0;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
