using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace SystemTracker.Views;

public sealed class InverseBoolConverter : IValueConverter
{
    public static readonly InverseBoolConverter Instance = new();
    public object Convert(object value, Type t, object p, CultureInfo c) => value is bool b && !b;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => value is bool b && !b;
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        value is bool b && b ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class PositiveToVisibilityConverter : IValueConverter
{
    public static readonly PositiveToVisibilityConverter Instance = new();
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        value is int i && i > 0 ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class LoadToBrushConverter : IValueConverter
{
    public static readonly LoadToBrushConverter Instance = new();
    private static readonly Brush Ok = Make(0x3D, 0xDC, 0x97), Warn = Make(0xFF, 0xC8, 0x57), Crit = Make(0xFF, 0x5C, 0x73);
    private static Brush Make(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }

    public object Convert(object value, Type t, object p, CultureInfo c) =>
        System.Convert.ToDouble(value) switch { >= 95 => Crit, >= 80 => Warn, _ => Ok };
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class SeverityToBrushConverter : IValueConverter
{
    public static readonly SeverityToBrushConverter Instance = new();
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        value as string == "critical"
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0x5C, 0x73))
            : new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57));
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class NotNullConverter : IValueConverter
{
    public static readonly NotNullConverter Instance = new();
    public object Convert(object value, Type t, object p, CultureInfo c) => value is not null;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
