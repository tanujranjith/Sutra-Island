using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;
using Size = System.Windows.Size;

namespace DynamicIsland.Windows.Views;

/// <summary>Compact battery reading. A missing reading is hidden by the parent.</summary>
public sealed class AirPodsBatteryRing : FrameworkElement
{
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(nameof(Percent), typeof(int?), typeof(AirPodsBatteryRing),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(AirPodsBatteryRing),
        new FrameworkPropertyMetadata(Brushes.LightBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(AirPodsBatteryRing),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(nameof(TextBrush), typeof(Brush), typeof(AirPodsBatteryRing),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    public int? Percent { get => (int?)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Percent is not int raw || ActualWidth <= 0 || ActualHeight <= 0) return;
        var value = Math.Clamp(raw, 0, 100);
        var center = new Point(8, ActualHeight / 2);
        const double radius = 6;
        var muted = new Pen(Brushes.DimGray, 1.5);
        dc.DrawEllipse(null, muted, center, radius, radius);
        if (value > 0)
        {
            var angle = Math.Min(value / 100d * 360, 359.99) * Math.PI / 180;
            var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
            var arc = new StreamGeometry();
            using (var shape = arc.Open())
            {
                shape.BeginFigure(new Point(center.X, center.Y - radius), false, false);
                shape.ArcTo(end, new Size(radius, radius), 0, value > 50, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(null, new Pen(Accent ?? Brushes.LightBlue, 1.5), arc);
        }
        var shown = value < 100 && value % 10 == 0 ? $"{value}–{value + 9}%" : $"{value}%";
        var text = new FormattedText($"{Label} {shown}", CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 10, TextBrush ?? Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = Math.Max(1, ActualWidth - 20), Trimming = TextTrimming.CharacterEllipsis };
        dc.DrawText(text, new Point(19, (ActualHeight - text.Height) / 2));
    }
}
