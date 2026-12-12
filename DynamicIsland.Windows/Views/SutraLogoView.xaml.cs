using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;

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
    // CroppedBitmap retains its whole source. Share the sheet while animations run,
    // then let it be collected even while the final pose remains visible.
    private static WeakReference<BitmapSource[]>? _cache;
    private static Task<BitmapSource[]>? _loading;
    private static BitmapSource? _still;
    private BitmapSource[]? _frames;
    private int _generation;
    internal bool HasAnimationFrames => _frames is not null;
    private TimeSpan? _started;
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
        LogoImage.Source = Still;
        Loaded += (_, _) => { if (IsVisible) Play(); };
        IsVisibleChanged += (_, _) => { if (IsVisible && IsLoaded) Play(); else Stop(); };
        Unloaded += (_, _) => Stop();
    }

    private static BitmapSource Still => _still ?? (BitmapSource)System.Windows.Application.Current.FindResource("SutraIslandLogo");

    private async void Play()
    {
        Stop();
        if (ReducedMotion || (_hasPlayed && !ReplayOnShow)) return;
        _hasPlayed = true;
        int generation = _generation;
        // Avoid flashing the finished logo before the first frame of the reveal.
        LogoImage.Source = null;
        try
        {
            var frames = await GetFramesAsync();
            if (generation != _generation || !IsLoaded || !IsVisible || ReducedMotion) return;
            _frames = frames;
            _frame = 0;
            LogoImage.Source = frames[_frame];
            CompositionTarget.Rendering += AdvanceFrame;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("Logo animation unavailable: {0}", ex.Message);
            if (generation == _generation) Stop();
        }
    }

    private static async Task<BitmapSource[]> GetFramesAsync()
    {
        if (_cache is not null && _cache.TryGetTarget(out var frames)) return frames;
        var loading = _loading ??= Task.Run(LoadFrames);
        try
        {
            frames = await loading;
            _cache = new(frames);
            // Make a standalone copy of just the last pose, at full resolution.
            if (_still is null)
            {
                var still = new WriteableBitmap(frames[^1]);
                still.Freeze();
                _still = still;
            }
            return frames;
        }
        finally { if (ReferenceEquals(_loading, loading)) _loading = null; }
    }

    private void Stop()
    {
        ++_generation;
        if (_frames is not null) CompositionTarget.Rendering -= AdvanceFrame;
        _started = null;
        _frames = null;
        LogoImage.Source = Still;
    }

    private void AdvanceFrame(object? sender, EventArgs e)
    {
        if (_frames is null) return;
        // Match the original clip duration even when startup work delays a render.
        var now = ((RenderingEventArgs)e).RenderingTime;
        _started ??= now;
        var index = (int)((now - _started.Value).TotalSeconds * 30);
        if (index >= _frames.Length - 1) { Stop(); return; }
        if (index <= _frame) return;
        _frame = index;
        LogoImage.Source = _frames[index];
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
        var atlas = LoadAtlas();
        return Enumerable.Range(0, FrameCount).Select(index =>
        {
            var frame = new CroppedBitmap(atlas, new Int32Rect((index % Columns) * FrameSize,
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
