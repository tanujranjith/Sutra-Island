using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Border = System.Windows.Controls.Border;
using Binding = System.Windows.Data.Binding;

namespace DynamicIsland.Windows.Views;

/// <summary>Crossfade two frozen images without animating the layout or decoding per frame.</summary>
public sealed class AlbumLayer : Border
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(AlbumLayer),
        new PropertyMetadata(null, (d, e) => ((AlbumLayer)d).Show((ImageSource?)e.NewValue)));
    public static readonly DependencyProperty ReducedMotionProperty = DependencyProperty.Register(
        nameof(ReducedMotion), typeof(bool), typeof(AlbumLayer),
        new PropertyMetadata(false, (d, e) => { if ((bool)e.NewValue) ((AlbumLayer)d).Finish(); }));

    public ImageSource? Source { get => (ImageSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public bool ReducedMotion { get => (bool)GetValue(ReducedMotionProperty); set => SetValue(ReducedMotionProperty, value); }
    public Stretch ImageStretch { get; set; } = Stretch.UniformToFill;
    private readonly Border _front = new();

    public AlbumLayer()
    {
        Child = _front;
        _front.SetBinding(CornerRadiusProperty, new Binding(nameof(CornerRadius)) { Source = this });
        IsVisibleChanged += (_, _) => { if (!IsVisible) Finish(); };
    }

    private void Finish()
    {
        _front.BeginAnimation(OpacityProperty, null);
        Background = null;
    }

    private void Show(ImageSource? image)
    {
        var previous = _front.Background;
        Finish();
        if (image is null) { _front.Background = null; return; }

        var brush = new ImageBrush(image) { Stretch = ImageStretch };
        brush.Freeze();
        _front.Background = brush;
        if (!IsVisible || ReducedMotion || previous is null) return;

        Background = previous;
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        fade.Completed += (_, _) => { if (ReferenceEquals(_front.Background, brush)) Finish(); };
        _front.BeginAnimation(OpacityProperty, fade);
    }
}
