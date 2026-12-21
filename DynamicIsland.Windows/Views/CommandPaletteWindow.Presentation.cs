using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
namespace DynamicIsland.Windows.Views;

public partial class CommandPaletteWindow
{
    private readonly DispatcherTimer _presentationMaintenance = new(DispatcherPriority.ContextIdle) { Interval = TimeSpan.FromMinutes(1) };
    private bool _maintenanceStarted, _presentationClosed, _presentationMotionEnabled;
    private int _presentationGeneration;
    private Rect? _paletteWorkArea;
    private Rect? _paletteAnchor;
    public bool IsDismissing { get; private set; }
    internal int HiddenWarmCount { get; private set; }
    internal double LastHiddenWarmMilliseconds { get; private set; }
    internal double PresentationProgress => PaletteMorph.RevealProgress;

    public void StartPresentationMaintenance()
    {
        if (_maintenanceStarted) return;
        _maintenanceStarted = true;
        _presentationMaintenance.Tick += OnPresentationMaintenance;
        SystemEvents.PowerModeChanged += OnPresentationPowerChanged;
        _presentationMaintenance.Start();
    }
    private void StopPresentationMaintenance()
    {
        _presentationClosed = true;
        _presentationMaintenance.Stop();
        _presentationMaintenance.Tick -= OnPresentationMaintenance;
        if (_maintenanceStarted) SystemEvents.PowerModeChanged -= OnPresentationPowerChanged;
    }
    private void OnPresentationMaintenance(object? sender, EventArgs e) => WarmHiddenPresentation();
    private void OnPresentationPowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume && !_presentationClosed)
            Dispatcher.BeginInvoke(WarmHiddenPresentation, DispatcherPriority.ContextIdle);
    }
    internal void WarmHiddenPresentation()
    {
        if (_presentationClosed || IsVisible || IsPriming) return;
        var watch = Stopwatch.StartNew();
        try
        {
            _viewModel.Reset(); Width = 640;
            WarmLayout(); HiddenWarmCount++;
            LastHiddenWarmMilliseconds = watch.Elapsed.TotalMilliseconds;
        }
        catch (Exception ex) { Trace.TraceWarning($"Palette idle preparation failed: {ex.Message}"); }
    }
    private double FitPaletteWidth(double width) => _paletteWorkArea is { } area
        ? Math.Min(width, Math.Max(1, area.Width - 16)) : width;

    private void QueuePalettePlacement()
    {
        var generation = _presentationGeneration;
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsVisible || IsPriming || IsDismissing || generation != _presentationGeneration) return;
            UpdateLayout();
            KeepOnScreen();
        }, DispatcherPriority.Loaded);
    }

    public void PresentFromIsland(Rect anchor, Rect workArea, bool reducedMotion, double? anchorScale = null)
    {
        var generation = ++_presentationGeneration;
        var start = IsVisible && IsDismissing ? PaletteMorph.RevealProgress : 0d;
        IsDismissing = false; _presentationMotionEnabled = !reducedMotion;
        _paletteWorkArea = workArea;
        _paletteAnchor = anchor;
        if (_searchMode == null) Width = FitPaletteWidth(_viewModel.PreferredPanelWidth);
        // The hidden, prewarmed HWND may still use the DPI of another display.
        // Move it to the physical Island monitor before WPF measures the visible list.
        if (anchorScale is > 0 && !IsVisible)
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
            var x = Math.Clamp(anchor.Left + (anchor.Width - Width) / 2,
                workArea.Left + 8, Math.Max(workArea.Left + 8, workArea.Right - Width - 8));
            var scale = anchorScale.Value;
            Interop.NativeMethods.SetWindowPos(handle, 0, (int)Math.Round(x * scale),
                (int)Math.Round((anchor.Bottom - 2) * scale), (int)Math.Round(Width * scale),
                (int)Math.Round((ActualHeight > 1 ? ActualHeight : 500) * scale),
                Interop.NativeMethods.SwpNoActivate | Interop.NativeMethods.SwpNoZOrder);
        }
        PaletteMorph.BeginAnimation(NotificationMorphHost.RevealProgressProperty, null);
        PaletteMorph.RevealProgress = reducedMotion ? 1 : start;
        Left = Math.Max(workArea.Left + 8, Math.Min(anchor.Left + anchor.Width / 2 - Width / 2, workArea.Right - Width - 8));
        // The host has a 14-DIP inset; its neck reaches four DIPs into the island.
        Top = Math.Max(workArea.Top, anchor.Bottom - 2);
        Show(); UpdateLayout(); KeepOnScreen(); QueuePalettePlacement();
        if (reducedMotion) return;
        var duration = Infrastructure.IslandMotion.Retarget(TimeSpan.FromMilliseconds(300), 1 - start, 1);
        var animation = new DoubleAnimation(start, 1, duration);
        animation.Completed += (_, _) =>
        {
            if (generation != _presentationGeneration || IsDismissing || !IsVisible) return;
            PaletteMorph.RevealProgress = 1;
            PaletteMorph.BeginAnimation(NotificationMorphHost.RevealProgressProperty, null);
        };
        PaletteMorph.BeginAnimation(NotificationMorphHost.RevealProgressProperty, animation);
    }
    public void Dismiss()
    {
        if (IsPriming || !IsVisible || IsDismissing) return;
        GptSelection = null;
        if (!_presentationMotionEnabled) { Hide(); return; }
        var generation = ++_presentationGeneration;
        IsDismissing = true;
        var start = PaletteMorph.RevealProgress;
        var animation = new DoubleAnimation(start, 0, Infrastructure.IslandMotion.Retarget(TimeSpan.FromMilliseconds(170), start, 1));
        animation.Completed += (_, _) => { if (generation == _presentationGeneration && IsDismissing) Hide(); };
        PaletteMorph.BeginAnimation(NotificationMorphHost.RevealProgressProperty, animation);
    }
    private void ResetPresentationMotion()
    {
        ++_presentationGeneration; IsDismissing = false;
        PaletteMorph.BeginAnimation(NotificationMorphHost.RevealProgressProperty, null);
        PaletteMorph.RevealProgress = 1;
    }
}
