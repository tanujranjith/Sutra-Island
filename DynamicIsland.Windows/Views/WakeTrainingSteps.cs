using System.Windows;
using System.Windows.Media;
using DynamicIsland.Windows.Services.Q;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace DynamicIsland.Windows.Views;

/// <summary>One mark per match. Only the current mark reacts to microphone updates.</summary>
public sealed class WakeTrainingSteps : FrameworkElement
{
    private static DependencyProperty MarkProperty<T>(string name, T initial) =>
        DependencyProperty.Register(name, typeof(T), typeof(WakeTrainingSteps),
            new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AcceptedCountProperty = MarkProperty(nameof(AcceptedCount), 0);
    public static readonly DependencyProperty ListeningProperty = MarkProperty(nameof(Listening), false);
    public static readonly DependencyProperty RetryProperty = MarkProperty(nameof(Retry), false);
    public static readonly DependencyProperty LevelProperty = MarkProperty(nameof(Level), 0d);
    public int AcceptedCount { get => (int)GetValue(AcceptedCountProperty); set => SetValue(AcceptedCountProperty, value); }
    public bool Listening { get => (bool)GetValue(ListeningProperty); set => SetValue(ListeningProperty, value); }
    public bool Retry { get => (bool)GetValue(RetryProperty); set => SetValue(RetryProperty, value); }
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    private static readonly Pen Pending = Stroke(116, 122, 135);
    private static readonly Pen Active = Stroke(153, 214, 255);
    private static readonly Pen Repeat = Stroke(255, 180, 82);
    private static readonly Pen Kept = Stroke(98, 237, 186);

    private static Pen Stroke(byte r, byte g, byte b)
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(r, g, b)), 2)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round
        };
        pen.Freeze();
        return pen;
    }

    protected override void OnRender(DrawingContext dc)
    {
        const int total = WakeDetectionPolicy.RequiredSamples;
        double step = ActualWidth / total, y = ActualHeight / 2;
        if (step < 22 || y < 11) return;
        for (var i = 0; i < total; i++)
        {
            double x = (i + .5) * step;
            var center = new Point(x, y);
            if (i < AcceptedCount)
            {
                dc.DrawEllipse(null, Kept, center, 10, 10);
                dc.DrawLine(Kept, new(x - 4, y), new(x - 1, y + 3));
                dc.DrawLine(Kept, new(x - 1, y + 3), new(x + 5, y - 3));
            }
            else if (i == AcceptedCount && Retry)
            {
                dc.DrawEllipse(null, Repeat, center, 10, 10);
                dc.DrawLine(Repeat, new(x, y - 5), new(x, y + 1));
                dc.DrawEllipse(Repeat.Brush, null, new(x, y + 4.5), 1.2, 1.2);
            }
            else if (i == AcceptedCount && Listening)
            {
                // The view model supplies zero for reduced motion. No animation timer.
                dc.DrawEllipse(null, Active, center, 10, 10);
                var height = 2 + 4 * Math.Clamp(Level, 0, 1);
                for (int bar = -1; bar <= 1; bar++)
                {
                    double bx = x + 4 * bar, half = bar == 0 ? height : height * .55;
                    dc.DrawLine(Active, new(bx, y - half), new(bx, y + half));
                }
            }
            else dc.DrawEllipse(null, Pending, center, 7, 7);
        }
    }
}
