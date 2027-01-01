using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Point = System.Windows.Point;

namespace DynamicIsland.Windows.Views;

/// <summary>Draw a continuous curve from the Island to a moving 54-DIP circle.</summary>
public sealed class WorkspaceBubble : System.Windows.Controls.Button
{
    private readonly TranslateTransform _translation = new();
    private FrameworkElement? _caption;
    private FrameworkElement? _face;
    private static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        "Gap", typeof(double), typeof(WorkspaceBubble),
        new FrameworkPropertyMetadata(-55d, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((WorkspaceBubble)d).PositionParts()));

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("Motion") is FrameworkElement motion) motion.RenderTransform = _translation;
        _caption = GetTemplateChild("Caption") as FrameworkElement;
        _face = GetTemplateChild("Face") as FrameworkElement;
        PositionParts();
    }

    private void PositionParts()
    {
        var y = (double)GetValue(GapProperty);
        _translation.Y = y;
        if (_caption != null) _caption.Opacity = Math.Clamp(y / 10, 0, 1);
        if (_face != null) _face.Opacity = Math.Clamp((y + 21) / 23, 0, 1);
    }

    private TaskCompletionSource<bool>? _motion;
    internal void Move(double gap, int duration, int delay = 0) => _ = MoveAsync(gap, duration, delay);

    internal Task<bool> MoveAsync(double gap, int duration, int delay = 0)
    {
        _motion?.TrySetResult(false);
        _motion = null;
        var from = (double)GetValue(GapProperty);
        BeginAnimation(GapProperty, null);
        SetValue(GapProperty, gap);
        if (duration == 0 || from == gap) return Task.FromResult(true);
        var completion = _motion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var motion = new DoubleAnimation(from, gap, TimeSpan.FromMilliseconds(duration + delay))
        {
            EasingFunction = new BubbleEase(delay / (double)(duration + delay), from < -50),
            FillBehavior = FillBehavior.Stop
        };
        Timeline.SetDesiredFrameRate(motion, 60);
        motion.Completed += (_, _) => completion.TrySetResult(true);
        BeginAnimation(GapProperty, motion);
        return completion.Task;
    }

    private sealed class BubbleEase(double delay, bool opening) : IEasingFunction
    {
        public double Ease(double t)
        {
            var p = Math.Clamp((t - delay) / (1 - delay), 0, 1);
            if (!opening) return p * p * (3 - 2 * p);
            return 1 - (1 - p * p) * Math.Exp(-6.9 * p) * (Math.Cos(5.5 * p) + 1.25 * Math.Sin(5.5 * p));
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double y = (double)GetValue(GapProperty);
        if (y >= 21 || y <= -27) return;
        var x = RenderSize.Width / 2;
        var k = Math.Sqrt(Math.Clamp((21 - y) / 31, 0, 1));
        var a = 29 * k;
        var b = 23 * k;
        var h = y + 28 - Math.Sqrt(27 * 27 - b * b);
        var neck = new StreamGeometry();
        using (var path = neck.Open())
        {
            path.BeginFigure(new Point(x - a, 0), true, true);
            path.BezierTo(new Point(x - a * .24, 0), new Point(x - b * .44, h * .7), new Point(x - b, h), true, false);
            path.LineTo(new Point(x + b, h), true, false);
            path.BezierTo(new Point(x + b * .44, h * .7), new Point(x + a * .24, 0), new Point(x + a, 0), true, false);
        }
        neck.Freeze();
        dc.DrawGeometry(System.Windows.Media.Brushes.Black, null, neck);
    }
}
