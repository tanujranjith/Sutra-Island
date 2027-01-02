using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace DynamicIsland.Windows.Views;

// The content keeps its final measured size. Only the surrounding material and
// rounded reveal mask grow, so notification text never stretches during entry.
public sealed class NotificationMorphHost : Grid
{
    internal System.Windows.Size? CompactOrigin { get; set; }
    internal bool IsIslandBanner { get; set; }
    internal bool IsDetachedBanner { get; set; }
    public bool ReleaseClipWhenSettled { get; set; }
    public bool PreserveLayoutRounding { get; set; }
    public bool BlendSurfaceWithContent { get; set; }
    public double ContentSurfaceOpacity { get; set; } = 1;
    public static readonly DependencyProperty RevealProgressProperty = DependencyProperty.Register(
        nameof(RevealProgress), typeof(double), typeof(NotificationMorphHost),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender,
            (owner, _) => ((NotificationMorphHost)owner).UpdateReveal()));

    private readonly RectangleGeometry _contentClip = new();
    private readonly TranslateTransform _contentOffset = new();
    private static readonly Brush Surface = FrozenBrush(Color.FromRgb(0, 0, 0));
    private static readonly Pen Edge = new(FrozenBrush(Color.FromArgb(22, 255, 255, 255)), 1);

    public static readonly DependencyProperty RevealFillProperty = DependencyProperty.Register(
        nameof(RevealFill), typeof(Brush), typeof(NotificationMorphHost),
        new FrameworkPropertyMetadata(Surface, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RevealStrokeProperty = DependencyProperty.Register(
        nameof(RevealStroke), typeof(Pen), typeof(NotificationMorphHost),
        new FrameworkPropertyMetadata(Edge, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush RevealFill
    {
        get => (Brush)GetValue(RevealFillProperty);
        set => SetValue(RevealFillProperty, value);
    }

    public Pen RevealStroke
    {
        get => (Pen)GetValue(RevealStrokeProperty);
        set => SetValue(RevealStrokeProperty, value);
    }

    public double RevealProgress
    {
        get => (double)GetValue(RevealProgressProperty);
        set => SetValue(RevealProgressProperty, value);
    }

    public NotificationMorphHost()
    {
        ClipToBounds = false;
        SizeChanged += (_, _) => UpdateReveal();
        Loaded += (_, _) => UpdateReveal();
    }

    internal Rect CurrentSurfaceBounds => Frame().Bounds;
    internal bool HasConnection => Frame().Neck > 0.001;

    private static Brush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color); brush.Freeze(); return brush;
    }

    private static double Ease(double value) => Infrastructure.IslandMotion.Smooth(value);
    private static double Mix(double start, double end, double amount) => start + (end - start) * amount;

    private (Rect Bounds, double Neck, double ContentOpacity) Frame()
    {
        var progress = Math.Clamp(RevealProgress, 0, 1);
        if (IsDetachedBanner)
        {
            var expansion = Ease(progress);
            var detachedWidth = Mix(Math.Min(ActualWidth, 160), ActualWidth, expansion);
            return (new Rect((ActualWidth - detachedWidth) / 2, 0, detachedWidth, ActualHeight * expansion), 0,
                Ease((progress - .18) / .6));
        }
        if (CompactOrigin is { } origin)
        {
            var expansion = IsIslandBanner ? Infrastructure.IslandMotion.Dashboard(progress, true) : Ease(progress / .83);
            var span = Mix(Math.Min(ActualWidth, origin.Width), ActualWidth, expansion);
            return (new Rect((ActualWidth - span) / 2, 0, span,
                Mix(Math.Min(ActualHeight, origin.Height), ActualHeight, expansion)), 0,
                IsIslandBanner ? Ease((progress - .26) / .51) : Ease((progress - .27) / .62));
        }
        var seed = Ease(progress / (90d / 380d));
        var growth = Ease((progress - 58d / 380d) / (192d / 380d));
        var settle = Ease((progress - 230d / 380d) / (150d / 380d));
        var width = Mix(Math.Min(ActualWidth, Mix(32, 46, seed)), ActualWidth, growth);
        var height = Mix(Math.Min(ActualHeight, Mix(12, 22, seed)), ActualHeight, growth);
        var top = Mix(-20, -2, growth) + 2 * settle;
        return (new Rect((ActualWidth - width) / 2, top, width, height),
            1 - Ease((progress - 230d / 380d) / (110d / 380d)),
            Ease((progress - 150d / 380d) / (170d / 380d)));
    }

    private void UpdateReveal()
    {
        if (Children.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        var frame = Frame();
        var child = Children[0];
        var radius = Math.Min(CompactOrigin.HasValue ? 30 : 18, Math.Min(frame.Bounds.Width, frame.Bounds.Height) / 2);
        _contentClip.Rect = new Rect(frame.Bounds.X, 0, frame.Bounds.Width, frame.Bounds.Height);
        _contentClip.RadiusX = _contentClip.RadiusY = radius;
        _contentOffset.Y = frame.Bounds.Y;
        // A reusable palette can grow after device discovery or a command switch.
        // Its settled content must not retain the previous animation's reveal mask.
        child.Clip = ReleaseClipWhenSettled && RevealProgress >= 1 ? null : _contentClip;
        child.RenderTransform = _contentOffset;
        child.Opacity = frame.ContentOpacity;
        var settled = RevealProgress >= 1;
        IsHitTestVisible = settled;
        if (!PreserveLayoutRounding)
            UseLayoutRounding = SnapsToDevicePixels = settled;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var frame = Frame();
        if (BlendSurfaceWithContent)
        {
            var targetAlpha = Math.Clamp(ContentSurfaceOpacity, 0, 1);
            var childAlpha = targetAlpha * frame.ContentOpacity;
            if (childAlpha >= targetAlpha) return;
            var remainingAlpha = (targetAlpha - childAlpha) / (1 - childAlpha);
            if (remainingAlpha < 1) drawingContext.PushOpacity(remainingAlpha);
            DrawSurface(drawingContext, frame.Bounds, frame.Neck);
            if (remainingAlpha < 1) drawingContext.Pop();
            return;
        }
        DrawSurface(drawingContext, frame.Bounds, frame.Neck);
    }

    private void DrawSurface(DrawingContext drawingContext, Rect bounds, double neck)
    {
        const double neckTop = -16;
        var radius = Math.Min(CompactOrigin.HasValue ? 30 : 18, Math.Min(bounds.Width, bounds.Height) / 2);
        var shoulder = Math.Min(34, bounds.Width / 2 - radius) * neck;
        if (shoulder <= 0.001 || bounds.Top <= neckTop)
        {
            drawingContext.DrawRoundedRectangle(RevealFill, RevealStroke, bounds, radius, radius);
            return;
        }

        // Trace the connected outline once. Combining two filled geometries
        // triangulates their overlap on the UI thread every animation frame.
        var center = bounds.Left + bounds.Width / 2;
        var waist = Math.Min(15, shoulder) * neck;
        var corner = new System.Windows.Size(radius, radius);
        var outline = new StreamGeometry();
        using (var path = outline.Open())
        {
            path.BeginFigure(new Point(bounds.Left + radius, bounds.Top), true, true);
            path.LineTo(new Point(center - shoulder, bounds.Top), true, true);
            path.BezierTo(new Point(center - waist, bounds.Top), new Point(center - waist, neckTop),
                new Point(center - shoulder, neckTop), true, true);
            path.LineTo(new Point(center + shoulder, neckTop), true, true);
            path.BezierTo(new Point(center + waist, neckTop), new Point(center + waist, bounds.Top),
                new Point(center + shoulder, bounds.Top), true, true);
            path.LineTo(new Point(bounds.Right - radius, bounds.Top), true, true);
            path.ArcTo(new Point(bounds.Right, bounds.Top + radius), corner, 0, false, SweepDirection.Clockwise, true, true);
            path.LineTo(new Point(bounds.Right, bounds.Bottom - radius), true, true);
            path.ArcTo(new Point(bounds.Right - radius, bounds.Bottom), corner, 0, false, SweepDirection.Clockwise, true, true);
            path.LineTo(new Point(bounds.Left + radius, bounds.Bottom), true, true);
            path.ArcTo(new Point(bounds.Left, bounds.Bottom - radius), corner, 0, false, SweepDirection.Clockwise, true, true);
            path.LineTo(new Point(bounds.Left, bounds.Top + radius), true, true);
            path.ArcTo(new Point(bounds.Left + radius, bounds.Top), corner, 0, false, SweepDirection.Clockwise, true, true);
        }
        outline.Freeze();
        drawingContext.DrawGeometry(RevealFill, RevealStroke, outline);
    }
}
