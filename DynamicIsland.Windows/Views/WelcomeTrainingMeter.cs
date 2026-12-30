using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Windows.Services.Q;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace DynamicIsland.Windows.Views;

/// <summary>The ring and optional detail rows read the same capture, never a simulated waveform.</summary>
public sealed class WelcomeTrainingMeter : FrameworkElement
{
    private const int Count = WakeDetectionPolicy.RequiredSamples;
    private static DependencyProperty Input<T>(string name, T value) =>
        DependencyProperty.Register(name, typeof(T), typeof(WelcomeTrainingMeter),
            new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MatchedProperty = Input(nameof(Matched), 0);
    public static readonly DependencyProperty StageProperty = Input(nameof(Stage), WakeTrainingStage.Idle);
    public static readonly DependencyProperty LevelProperty = Input(nameof(Level), 0d);
    public static readonly DependencyProperty TracesProperty = Input<float[][]>(nameof(Traces), []);
    public static readonly DependencyProperty ReducedMotionProperty = Input(nameof(ReducedMotion), false);

    public int Matched { get => (int)GetValue(MatchedProperty); set => SetValue(MatchedProperty, value); }
    public WakeTrainingStage Stage { get => (WakeTrainingStage)GetValue(StageProperty); set => SetValue(StageProperty, value); }
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public float[][] Traces { get => (float[][])GetValue(TracesProperty); set => SetValue(TracesProperty, value); }
    public bool ReducedMotion { get => (bool)GetValue(ReducedMotionProperty); set => SetValue(ReducedMotionProperty, value); }
    public bool IsSampleList { get; set; }

    private static Brush Ink(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    internal static readonly Brush Ice = Ink(153, 214, 255), Mint = Ink(98, 237, 186),
        Amber = Ink(255, 180, 82), Muted = Ink(175, 180, 191);
    private static readonly Brush IceFill = Ink(14, 34, 50), RetryFill = Ink(50, 30, 8),
        MintFill = Ink(17, 52, 40), Dim = Ink(64, 68, 75), Track = Ink(41, 44, 49);
    private static readonly Typeface Face = new(new System.Windows.Media.FontFamily("Segoe UI Variable Text"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Geometry[] Segments = Enumerable.Range(0, Count).Select(Segment).ToArray();
    private static Pen Stroke(Brush ink, double width) => new(ink, width)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    private static Point Polar(double position, double radius)
    {
        var angle = Math.Tau * position - Math.PI / 2;
        return new(134 + radius * Math.Cos(angle), 134 + radius * Math.Sin(angle));
    }

    private static Geometry Segment(int index)
    {
        var path = new StreamGeometry();
        using (var pen = path.Open())
        {
            pen.BeginFigure(Polar((index + .05) / Count, 121), false, false);
            pen.ArcTo(Polar((index + .95) / Count, 121), new System.Windows.Size(121, 121), 0,
                false, SweepDirection.Clockwise, true, false);
        }
        path.Freeze();
        return path;
    }

    private static void Check(DrawingContext dc, Point center, double size, Brush fill, Brush ink)
    {
        var stroke = Stroke(ink, size * .19);
        dc.DrawEllipse(fill, null, center, size, size);
        var bend = new Point(center.X - size * .18, center.Y + size * .33);
        dc.DrawLine(stroke, new(center.X - size * .48, center.Y), bend);
        dc.DrawLine(stroke, bend, new(center.X + size * .48, center.Y - size * .34));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!IsVisible || ActualWidth < 1 || ActualHeight < 1) return;
        if (IsSampleList) DrawRows(dc); else DrawOrbit(dc);
    }

    private void DrawOrbit(DrawingContext dc)
    {
        bool listening = Stage == WakeTrainingStage.Listening, retry = Stage == WakeTrainingStage.Retry;
        var level = listening && !ReducedMotion ? Math.Clamp(Level, 0, 1) : 0;
        var accent = retry ? Amber : Ice;
        for (var i = 0; i < Count; i++)
        {
            var active = i == Matched && (listening || retry || Stage == WakeTrainingStage.Checking);
            dc.DrawGeometry(null, Stroke(i < Matched ? Mint : active ? accent : Track, 8), Segments[i]);
            if (!active) continue;
            var marker = Polar((i + .5) / Count, 121);
            if (retry)
            {
                dc.DrawEllipse(System.Windows.Media.Brushes.Black, null, marker, 15, 15);
                dc.DrawEllipse(null, Stroke(Amber, 2), marker, 9, 9);
                dc.DrawLine(Stroke(Amber, 2), new(marker.X, marker.Y - 4), new(marker.X, marker.Y + 1));
                dc.DrawEllipse(Amber, null, new(marker.X, marker.Y + 5), 1, 1);
            }
            else dc.DrawEllipse(Ice, null, marker, 6 + 4 * level, 6 + 4 * level);
        }
        var center = new Point(134, 134);
        dc.DrawEllipse(null, Stroke(Track, 1.5), center, 78 + 4 * level, 78 + 4 * level);
        dc.DrawEllipse(null, Stroke(retry ? RetryFill : IceFill, 1.5), center, 96 + 7 * level, 96 + 7 * level);
        if (listening && !ReducedMotion)
        {
            var stroke = Stroke(Ice, 2.6);
            var trace = Matched < Traces.Length ? Traces[Matched] : Array.Empty<float>();
            for (var i = 0; i < 64; i++)
            {
                var angle = i / 64d;
                var recorded = trace.Length == 0 ? 0 : trace[i * trace.Length / 64];
                dc.DrawLine(stroke, Polar(angle, 88), Polar(angle, 90 + level * 10 + recorded * 11));
            }
        }
        if (Stage == WakeTrainingStage.Complete)
        {
            var badge = Polar(.375, 121);
            dc.DrawEllipse(System.Windows.Media.Brushes.Black, null, badge, 24, 24);
            Check(dc, badge, 19, Mint, System.Windows.Media.Brushes.Black);
        }
    }

    private void DrawRows(DrawingContext dc)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        void Label(string text, double x, double y, Brush color) =>
            dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
                Face, 15, color, dpi), new(x, y - 10));
        for (var row = 0; row < Count; row++)
        {
            var center = new Point(ActualWidth - 28, (row + .5) * ActualHeight / Count);
            var y = center.Y;
            bool done = row < Matched, active = row == Matched &&
                Stage is WakeTrainingStage.Listening or WakeTrainingStage.Checking or WakeTrainingStage.Retry;
            bool retry = active && Stage == WakeTrainingStage.Retry;
            if (active) dc.DrawRoundedRectangle(retry ? RetryFill : IceFill, null, new(0, y - 22, ActualWidth, 44), 13, 13);
            Label((row + 1).ToString("D2"), 14, y, retry ? Amber : active ? Ice : done ? System.Windows.Media.Brushes.White : Muted);
            var trace = row < Traces.Length ? Traces[row] : Array.Empty<float>();
            if (retry) Label("Waiting to retry", 57, y, Amber);
            else if (done && trace.Length == 0) Label("Matched", 57, y, Mint);
            else
            {
                var bars = Math.Max(24, trace.Length);
                for (var i = 0; i < bars; i++)
                {
                    var x = 56 + i * (ActualWidth - 121) / (bars - 1);
                    var amplitude = i < trace.Length ? Math.Clamp(trace[i], 0, 1) : 0;
                    var height = 4 + amplitude * 30;
                    dc.DrawRoundedRectangle(done ? Mint : active && amplitude > 0 ? Ice : Dim, null,
                        new(x - 2, y - height / 2, 4, height), 2, 2);
                }
            }
            if (done) Check(dc, center, 11, MintFill, Mint);
            else if (active && Stage == WakeTrainingStage.Listening)
            {
                var pen = Stroke(Ice, 1.6);
                dc.DrawRoundedRectangle(null, pen, new(center.X - 3, y - 8, 6, 11), 3, 3);
                dc.DrawLine(pen, new(center.X, y + 5), new(center.X, y + 8));
                dc.DrawLine(pen, new(center.X - 3, y + 8), new(center.X + 3, y + 8));
            }
            else
            {
                var pen = Stroke(retry ? Amber : active ? Ice : Dim, 1.6);
                dc.DrawEllipse(null, pen, center, 8, 8);
                if (active)
                {
                    dc.DrawLine(pen, center, new(center.X, y - 4));
                    dc.DrawLine(pen, center, new(center.X + 3, y + 2));
                }
            }
        }
    }
}
