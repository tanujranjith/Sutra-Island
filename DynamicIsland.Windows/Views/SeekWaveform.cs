using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;

namespace DynamicIsland.Windows.Views;

/// <summary>A lightweight, decorative seek indicator. It does not represent the track's audio data.</summary>
public sealed class SeekWaveform : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(SeekWaveform),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty WaveBrushProperty = DependencyProperty.Register(
        nameof(WaveBrush), typeof(Brush), typeof(SeekWaveform),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsScrubbingProperty = DependencyProperty.Register(
        nameof(IsScrubbing), typeof(bool), typeof(SeekWaveform),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public Brush WaveBrush { get => (Brush)GetValue(WaveBrushProperty); set => SetValue(WaveBrushProperty, value); }
    public bool IsScrubbing { get => (bool)GetValue(IsScrubbingProperty); set => SetValue(IsScrubbingProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0 || WaveBrush is null) return;
        const int count = 52;
        var slot = ActualWidth / count;
        var width = Math.Max(.5, Math.Min(3, slot * .55));
        var fraction = Math.Clamp(Progress / 100d, 0, 1);
        for (var i = 0; i < count; i++)
        {
            var envelope = .34 + .66 * Math.Abs(Math.Sin(i * .71) * Math.Cos(i * .19));
            var distance = Math.Abs((i + .5) / count - fraction);
            var lift = IsScrubbing ? Math.Max(0, 1 - distance * 7) : 0;
            var height = Math.Max(2, (ActualHeight - 3) * envelope * (.6 + .4 * lift));
            if ((i + .5) / count > fraction) dc.PushOpacity(.25);
            dc.DrawRoundedRectangle(WaveBrush, null,
                new Rect(i * slot + (slot - width) / 2, (ActualHeight - height) / 2, width, height),
                width / 2, width / 2);
            if ((i + .5) / count > fraction) dc.Pop();
        }
    }
}
