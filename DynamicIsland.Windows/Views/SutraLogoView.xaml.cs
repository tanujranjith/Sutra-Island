using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DynamicIsland.Windows.Views;

/// <summary>Plays the supplied 60 fps ribbon reveal, sampled to 30 fps, whenever its branding surface becomes visible.</summary>
public partial class SutraLogoView : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty ReducedMotionProperty = DependencyProperty.Register(
        nameof(ReducedMotion), typeof(bool), typeof(SutraLogoView),
        new PropertyMetadata(false, OnReducedMotionChanged));
    private const int FrameSize = 280;
    private const int Columns = 12;
    private const int FrameCount = 115;
    private static readonly BitmapSource Atlas = LoadAtlas();
    private static readonly BitmapSource[] Frames = LoadFrames();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1000.0 / 30.0) };
    private int _frame;
    private bool _hasPlayed;

    public bool ReplayOnShow { get; set; } = true;

    public bool ReducedMotion
    {
        get => (bool)GetValue(ReducedMotionProperty);
        set => SetValue(ReducedMotionProperty, value);
    }

    public SutraLogoView()
    {
        InitializeComponent();
        LogoImage.Source = Frames[^1];
        _timer.Tick += AdvanceFrame;
        Loaded += (_, _) => { if (IsVisible) Play(); };
        IsVisibleChanged += (_, _) => { if (IsVisible && IsLoaded) Play(); else Stop(); };
        Unloaded += (_, _) => Stop();
    }

    private void Play()
    {
        Stop();
        if (ReducedMotion || (_hasPlayed && !ReplayOnShow)) return;
        _hasPlayed = true;
        _frame = 0;
        LogoImage.Source = Frames[_frame++];
        _timer.Start();
    }

    private void Stop()
    {
        _timer.Stop();
        LogoImage.Source = Frames[^1];
    }

    private void AdvanceFrame(object? sender, EventArgs e)
    {
        if (_frame >= Frames.Length)
        {
            _timer.Stop();
            LogoImage.Source = Frames[^1];
            return;
        }
        LogoImage.Source = Frames[_frame++];
    }

    private static BitmapSource LoadAtlas()
    {
        var uri = new Uri("pack://application:,,,/DynamicIsland.Windows;component/Assets/sutra-logo-animation.png");
        using var stream = System.Windows.Application.GetResourceStream(uri)?.Stream
            ?? throw new InvalidOperationException("The Sutra Island logo animation is missing.");
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource[] LoadFrames()
    {
        return Enumerable.Range(0, FrameCount).Select(index =>
        {
            var frame = new CroppedBitmap(Atlas, new Int32Rect((index % Columns) * FrameSize,
                (index / Columns) * FrameSize, FrameSize, FrameSize));
            frame.Freeze();
            return (BitmapSource)frame;
        }).ToArray();
    }

    private static void OnReducedMotionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var logo = (SutraLogoView)sender;
        if ((bool)e.NewValue) logo.Stop();
        else if (logo.IsVisible && logo.IsLoaded) logo.Play();
    }
}
