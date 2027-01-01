using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using DynamicIsland.Windows.Services.Flow;

namespace DynamicIsland.Windows.Views;

/// <summary>
/// Sutra Flow's dot-matrix display, drawn inside the island while dictating.
/// Listening: columns of lit dots ripple out from the center with your voice.
/// Released: the columns flatten into one row. Polishing: a diagonal shimmer sweeps
/// across. Pasted: the dots draw a green check. Error: a red X.
/// Only renders frames while visible, so it costs nothing when idle.
/// </summary>
public sealed class FlowDotMatrixView : FrameworkElement
{
    private const int Rows = 5;
    private static readonly (int dc, int row)[] CheckPath = [(-3, 2), (-2, 3), (-1, 4), (0, 3), (1, 2), (2, 1), (3, 0)];
    private static readonly Color Unlit = Color.FromRgb(0x30, 0x31, 0x38);
    private static readonly Color White = Color.FromRgb(0xF5, 0xF5, 0xFA);
    private static readonly Color Green = Color.FromRgb(0x78, 0xE1, 0xA0);
    private static readonly Color Red = Color.FromRgb(0xFF, 0x7A, 0x7A);
    private static readonly Color Ice = Color.FromRgb(0x99, 0xD6, 0xFF);
    private static readonly Color Lavender = Color.FromRgb(0xB9, 0xA5, 0xFD);

    private FlowController? _controller;
    private FlowState _state = FlowState.Idle;
    private long _stateAt;
    private long _shownAt;
    private bool _rendering;
    private readonly float[] _history = new float[64];
    private int _historyHead;
    private TimeSpan? _lastFrame;
    private double _levelSamples;
    private float[] _seeds = [];
    private readonly Dictionary<Color, SolidColorBrush> _brushes = [];

    private static readonly RadialGradientBrush VoiceLight = CreateVoiceLight();
    private static RadialGradientBrush CreateVoiceLight()
    {
        var light = new RadialGradientBrush();
        light.GradientStops.Add(new GradientStop(Color.FromArgb(245,255,218,156),0));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(206,244,115,162),.28));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(130,157,125,255),.52));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(65,79,201,248),.77));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0,79,201,248),1));
        light.Freeze();
        return light;
    }

    private bool _reducedMotion;
    public bool ReducedMotion
    {
        get => _reducedMotion;
        set { if (_reducedMotion != value) { _reducedMotion = value; UpdateRendering(); } }
    }

    internal bool IsRendering => _rendering;
    private bool NeedsFrames => _state switch
    {
        FlowState.Listening => true,
        FlowState.Polishing => !ReducedMotion,
        FlowState.Released => !ReducedMotion && System.Diagnostics.Stopwatch.GetElapsedTime(_stateAt).TotalSeconds < .24,
        FlowState.Pasted => !ReducedMotion && System.Diagnostics.Stopwatch.GetElapsedTime(_stateAt).TotalSeconds < .39,
        FlowState.Error => !ReducedMotion && System.Diagnostics.Stopwatch.GetElapsedTime(_stateAt).TotalSeconds < .24,
        _ => false
    };

    public void Attach(FlowController controller) => _controller = controller;
    /// <summary>Where the voice level comes from when no Flow controller is attached (the assistant's dots).</summary>
    public Func<float>? LevelSource { get; set; }

    /// <summary>Shows a state. Called by the island window on the UI thread.</summary>
    public void SetState(FlowState state)
    {
        if (state == _state) return;
        if (_state == FlowState.Idle) { _shownAt = System.Diagnostics.Stopwatch.GetTimestamp(); Array.Clear(_history); }
        _state = state;
        _lastFrame = null;
        _levelSamples = 0;
        _stateAt = System.Diagnostics.Stopwatch.GetTimestamp();
        UpdateRendering();
    }

    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);
        IsVisibleChanged -= OnVisibleChanged;
        IsVisibleChanged += OnVisibleChanged;
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateRendering();

    private void UpdateRendering()
    {
        var want = IsVisible && NeedsFrames;
        if (want == _rendering) { InvalidateVisual(); return; }
        _rendering = want;
        if (want) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
        InvalidateVisual();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        // Invalidate once at the final pose, then unsubscribe until the next transition.
        if (!NeedsFrames) { UpdateRendering(); return; }
        if (_state == FlowState.Listening && (_controller is not null || LevelSource is not null))
        {
            // Sample history in time, so the ripple travels at the same speed on 60 and 144 Hz screens.
            var now = ((RenderingEventArgs)e).RenderingTime;
            _levelSamples += _lastFrame is { } last ? Math.Clamp((now - last).TotalSeconds * 60, 0, 4) : 1;
            _lastFrame = now;
            if (_levelSamples < 1 && (ReducedMotion || System.Diagnostics.Stopwatch.GetElapsedTime(_shownAt).TotalSeconds > .24)) return;
            if (_levelSamples >= 1)
            {
                var level = _controller?.Level ?? LevelSource!.Invoke();
                while (_levelSamples >= 1)
                {
                    _history[_historyHead] = level;
                    _historyHead = (_historyHead + 1) % _history.Length;
                    _levelSamples--;
                }
            }
        }
        InvalidateVisual();
    }

    private float HistoryAt(int age)
    {
        var i = (_historyHead - 1 - age) % _history.Length;
        if (i < 0) i += _history.Length;
        return _history[i];
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 40 || h < 20) return;

        if (_controller != null && _state == FlowState.Listening && !_controller.Paused)
        {
            var energy = ReducedMotion ? .25 : Math.Clamp((HistoryAt(0) + HistoryAt(1) + HistoryAt(2)) / 3d, 0, 1);
            dc.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
            dc.DrawEllipse(VoiceLight, null, new Point(w/2,h+2), w*(.40+.1*energy), h*(.36+.64*energy));
            dc.Pop();
            if (_controller.Mode == "Hold") return;
        }

        // Grid geometry: keep dots round and evenly spaced, centered in the island.
        var gridH = Math.Min(h - 20, 40);
        var pitchY = gridH / (Rows - 1);
        var pitchX = Math.Max(7.0, pitchY * 0.92);
        var cols = Math.Max(9, (int)((w - 44) / pitchX) + 1);
        if (cols % 2 == 0) cols--;
        var gridW = (cols - 1) * pitchX;
        var x0 = (w - gridW) / 2;
        var y0 = (h - gridH) / 2;
        var radius = Math.Min(pitchX, pitchY) * 0.23;
        if (_seeds.Length != cols * Rows)
        {
            var rng = new Random(7);
            _seeds = Enumerable.Range(0, cols * Rows).Select(_ => (float)rng.NextDouble()).ToArray();
        }

        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        var sinceShown = System.Diagnostics.Stopwatch.GetElapsedTime(_shownAt, now).TotalSeconds;
        var since = System.Diagnostics.Stopwatch.GetElapsedTime(_stateAt, now).TotalSeconds;
        var center = (cols - 1) / 2.0;
        var midRow = (Rows - 1) / 2.0;
        var reducedMotion = ReducedMotion;
        var released = _state == FlowState.Released ? (reducedMotion ? 1 : Smooth(since / 0.24)) : 0;
        var polishing = _state == FlowState.Polishing;
        var shimmerPosition = polishing ? -4 + (reducedMotion ? 0.5 : (since % 1.15) / 1.15) * (cols + 8) : 0;
        var polishingBaseline = polishing && !reducedMotion ? 0.85 * (1 - Smooth(since / 0.35)) : 0;
        var errorOn = _state == FlowState.Error ? (reducedMotion ? 1 : Smooth(since / 0.18)) : 0;
        var showLevels = _state is FlowState.Listening or FlowState.Released;

        for (var c = 0; c < cols; c++)
        {
            var height = 0.0;
            if (showLevels)
            {
                // Each column shows a past voice level, so sound ripples outward.
                var distFromCenter = Math.Abs(c - center);
                var age = (int)Math.Round(distFromCenter * 1.6);
                var envelope = 1 - Math.Pow(distFromCenter / (center + 1), 2) * 0.55;
                var level = HistoryAt(age) * envelope;
                height = _state == FlowState.Released
                    ? Math.Max(0.6, level * Rows * (1 - released)) * (1 - released) + released
                    : Math.Max(0.6, level * Rows * 1.15);
            }

            if (_state == FlowState.Listening && _controller?.Mode == "Hands-free")
            {
                var barHeight = _controller.Paused ? 3 : Math.Clamp(height / Rows * gridH, 3, Math.Max(3, gridH));
                dc.DrawRoundedRectangle(Brush(Ice), null,
                    new Rect(x0 + c * pitchX - 2, (h - barHeight) / 2, 4, barHeight), 2, 2);
                continue;
            }

            for (var r = 0; r < Rows; r++)
            {
                var seed = _seeds[c * Rows + r];
                // Dissolve in: dots appear in a scattered order over the first ~240 ms, inside the entry spring.
                var appear = reducedMotion ? 1 : Smooth((sinceShown - seed * 0.14) / 0.1);
                if (appear <= 0) continue;

                var on = 0.0;
                var color = _controller != null && _state is (FlowState.Listening or FlowState.Released or FlowState.Polishing)
                    ? Ice : White;
                var grow = 0.0;
                var rowDist = Math.Abs(r - midRow);
                switch (_state)
                {
                    case FlowState.Listening:
                    case FlowState.Released:
                    {
                        on = Math.Clamp(height / 2 + 0.5 - rowDist, 0, 1);
                        if (r == (int)midRow && _state == FlowState.Released) on = Math.Max(on, 0.85 * released);
                        break;
                    }
                    case FlowState.Polishing:
                    {
                        var band = c + (r - midRow) * 1.4;
                        var shimmer = Math.Exp(-Math.Pow(band - shimmerPosition, 2) / 5.0);
                        var baseline = r == (int)midRow ? polishingBaseline : 0;
                        on = Math.Max(baseline, shimmer);
                        grow = shimmer * 0.25;
                        break;
                    }
                    case FlowState.Pasted:
                    {
                        var index = CheckIndex(c, r, center);
                        if (index >= 0) { on = reducedMotion ? 1 : Smooth((since - index * 0.045) / 0.12); color = Green; grow = 0.15 * on; }
                        break;
                    }
                    case FlowState.Error:
                    {
                        if (IsCross(c, r, center)) { on = errorOn; color = Red; grow = 0.1 * on; }
                        break;
                    }
                }

                on = Math.Round(on * 20) / 20;
                appear = Math.Round(appear * 10) / 10;
                if (_controller != null && on == 0) continue;
                var fill = Mix(Unlit, color, on);
                // Fade from the island background on the way in.
                fill = Color.FromArgb((byte)(255 * appear), fill.R, fill.G, fill.B);
                var rad = radius * (1 + grow);
                dc.DrawEllipse(Brush(fill), null, new Point(x0 + c * pitchX, y0 + r * pitchY), rad, rad);
            }
        }
    }

    // A check drawn on the 5-row grid: down-right stroke then a longer up-right stroke.
    private static int CheckIndex(int c, int r, double center)
    {
        var cx = (int)Math.Round(center);
        for (var i = 0; i < CheckPath.Length; i++)
            if (c == cx + CheckPath[i].dc && r == CheckPath[i].row) return i;
        return -1;
    }

    private static bool IsCross(int c, int r, double center)
    {
        var dc = c - (int)Math.Round(center);
        return Math.Abs(dc) <= 2 && (dc == r - 2 || dc == 2 - r);
    }

    private SolidColorBrush Brush(Color color)
    {
        if (_brushes.TryGetValue(color, out var brush)) return brush;
        if (_brushes.Count > 512) _brushes.Clear();
        brush = new SolidColorBrush(color);
        brush.Freeze();
        _brushes[color] = brush;
        return brush;
    }

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>The lavender used for the island rim while Flow is active.</summary>
    public static Color RimColor => Lavender;
}
