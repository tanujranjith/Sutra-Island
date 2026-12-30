using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Size = System.Windows.Size;

namespace DynamicIsland.Windows.Views;

/// <summary>Scroll only the overflowing line, without moving or resizing the compact pill.</summary>
public sealed class ScrollingMediaTitle : Decorator
{
    private readonly TranslateTransform _offset = new();
    private readonly TextBlock _label = new() { TextWrapping = TextWrapping.NoWrap };
    private double _travel;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(ScrollingMediaTitle),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure,
            (d, e) => ((ScrollingMediaTitle)d).UpdateLabel()));
    public static readonly DependencyProperty ReducedMotionProperty = DependencyProperty.Register(
        nameof(ReducedMotion), typeof(bool), typeof(ScrollingMediaTitle),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure,
            (d, e) => ((ScrollingMediaTitle)d).UpdateLabel()));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool ReducedMotion { get => (bool)GetValue(ReducedMotionProperty); set => SetValue(ReducedMotionProperty, value); }

    public ScrollingMediaTitle()
    {
        ClipToBounds = true;
        _label.RenderTransform = _offset;
        Child = _label;
        IsVisibleChanged += (_, _) => Scroll();
    }

    private void UpdateLabel()
    {
        _label.Text = Text;
        _label.TextTrimming = ReducedMotion ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        _travel = double.NaN; // Restart even for two different titles of identical width.
        _offset.BeginAnimation(TranslateTransform.XProperty, null);
    }

    protected override Size MeasureOverride(Size available)
    {
        _label.Measure(ReducedMotion ? available : new Size(double.PositiveInfinity, available.Height));
        return new Size(Math.Min(available.Width, _label.DesiredSize.Width), _label.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var travel = ReducedMotion || size.Width <= 0 ? 0 : Math.Max(0, _label.DesiredSize.Width - size.Width);
        _label.Arrange(new Rect(0, 0, size.Width + travel, size.Height));
        if (_travel != travel)
        {
            _travel = travel;
            Scroll();
        }
        return size;
    }

    private void Scroll()
    {
        _offset.BeginAnimation(TranslateTransform.XProperty, null);
        if (!IsVisible || ReducedMotion || double.IsNaN(_travel) || _travel <= 1) return;
        var slide = new DoubleAnimation(0, -_travel, TimeSpan.FromSeconds(Math.Max(1, _travel / 36)))
        {
            BeginTime = TimeSpan.FromSeconds(1),
            AccelerationRatio = .1,
            DecelerationRatio = .1,
            FillBehavior = FillBehavior.HoldEnd
        };
        _offset.BeginAnimation(TranslateTransform.XProperty, slide);
    }
}
