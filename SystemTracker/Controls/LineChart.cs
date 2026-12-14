using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SystemTracker.Controls;

public sealed class ChartSeries
{
    public string Name { get; init; } = "";
    public Color Color { get; init; } = Colors.DodgerBlue;
    public IReadOnlyList<double> Values { get; init; } = Array.Empty<double>();
}

public sealed class LineChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(
        nameof(Series), typeof(IReadOnlyList<ChartSeries>), typeof(LineChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxYProperty = DependencyProperty.Register(
        nameof(MaxY), typeof(double), typeof(LineChart),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(LineChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ChartSeries>? Series { get => (IReadOnlyList<ChartSeries>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public double MaxY { get => (double)GetValue(MaxYProperty); set => SetValue(MaxYProperty, value); }
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    private static readonly Typeface Face = new("Segoe UI");
    private static readonly Pen GridPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x2E, 0x32, 0x55)), 1));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xC8)));

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth; var h = ActualHeight;
        if (w < 80 || h < 60) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        const double left = 52, right = 10, top = 10, bottom = 8;
        var plot = new Rect(left, top, w - left - right, h - top - bottom);
        var series = Series ?? Array.Empty<ChartSeries>();

        var max = double.IsNaN(MaxY)
            ? NiceMax(series.SelectMany(s => s.Values).DefaultIfEmpty(1).Max())
            : MaxY;

        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Bottom - plot.Height * i / 4;
            dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = (max * i / 4).ToString(max >= 100 ? "0" : "0.#", CultureInfo.CurrentCulture) + (Unit.Length > 0 && i == 4 ? " " + Unit : "");
            var ft = Text(label, 11);
            dc.DrawText(ft, new Point(plot.Left - ft.Width - 6, y - ft.Height / 2));
        }

        foreach (var s in series)
        {
            var v = s.Values;
            if (v.Count < 2) continue;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                for (var i = 0; i < v.Count; i++)
                {
                    var x = plot.Left + plot.Width * i / (v.Count - 1);
                    var y = plot.Bottom - plot.Height * Math.Clamp(v[i] / max, 0, 1);
                    if (i == 0) ctx.BeginFigure(new Point(x, y), false, false);
                    else ctx.LineTo(new Point(x, y), true, true);
                }
            }
            geo.Freeze();
            var brush = new SolidColorBrush(s.Color); brush.Freeze();
            var pen = new Pen(brush, 1.8) { LineJoin = PenLineJoin.Round }; pen.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        var lx = plot.Right;
        foreach (var s in series.Reverse())
        {
            var ft = Text(s.Name, 11);
            lx -= ft.Width + 22;
            var b = new SolidColorBrush(s.Color); b.Freeze();
            dc.DrawRectangle(b, null, new Rect(lx, plot.Top + 4, 10, 10));
            dc.DrawText(ft, new Point(lx + 14, plot.Top + 1));
        }
    }

    private static FormattedText Text(string s, double size) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, TextBrush, 1.0);

    private static double NiceMax(double v)
    {
        if (v <= 1) return 1;
        var pow = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (var m in new[] { 1.0, 2, 2.5, 5 })
            if (v <= m * pow) return m * pow;
        return 10 * pow;
    }
}
