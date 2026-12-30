using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Infrastructure.CommandPalette;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private ActivityBubbleLayout _bubbleLayout;
    private readonly DispatcherTimer _timerHoverDelay = new() { Interval = TimeSpan.FromMilliseconds(195) };

    private void InitializeActivityBubbles()
    {
        _timerHoverDelay.Tick += (_, _) =>
        {
            _timerHoverDelay.Stop();
            if (CompactTimerOrb.IsMouseOver && CompactTimerOrb.IsVisible) BeginTimerPeek();
        };
        Closed += (_, _) => _timerHoverDelay.Stop();
        foreach (var service in new[]{ UpdateBubble, InboxBubble })
        {
            service.MouseEnter+=ActivityGroup_Changed;
            service.MouseLeave+=ActivityGroup_Changed;
            service.IsVisibleChanged+=(_,_)=>RefreshActivityLayout();
        }
    }

    private void ActivityGroup_Changed(object sender, System.Windows.Input.MouseEventArgs args)
        => RefreshActivityLayout();

    private void RefreshActivityLayout()
    {
        if (!IsLoaded || _viewModel.IsExpanded) return;
        var metrics = Metrics();
        UpdateTimerOrbLayout(metrics.cW, metrics.cH);
        UpdatePrivacyIndicatorLayout(metrics.cW, metrics.cH);
    }

    private double _serviceX,_inboxX;
    private void RepositionServiceBubbles()
    {
        // The native popups retain their own focus and capture rules but use the
        // last slot of the same fan as the in-window activities.
        var x=_bubbleLayout.Center(Math.Max(0,_bubbleLayout.Count-1));
        if (_orbit!=null && _orbit!=InboxBubble && _orbit!=UpdateBubble)
            x+=Math.Max(0,ActivityWidth/2+_bubbleLayout.Size/2+10-_bubbleLayout.First);
        var other=x;
        if (InboxBubblePopup.IsOpen && UpdateProgressPopup.IsOpen && UpdateBubble.IsVisible)
            other-= _bubbleLayout.Center(1)-_bubbleLayout.Center(0);
        if (Math.Abs(x-_serviceX)<.01 && Math.Abs(other-_inboxX)<.01) return;
        _serviceX=x; _inboxX=other;
        RepositionUpdateProgressCard();
    }
    private double ServiceLeft(double target,double width) =>
        _serviceX>0 ? target/2+_serviceX-width/2 : target+8;

    private void UpdateActivityBubbles()
    {
        var transfer = WorkspaceTransfers.FirstOrDefault(t => t.IsBusy);
        var compact = _viewModel.IsCompact && !_timerPanelOpen && !WorkspaceMenuOpen && !_flowOverlayActive;
        var timer = _viewModel.ShowTimerOrb;
        var hasTransfer = compact && transfer != null;
        var focus = compact && _viewModel.FocusSessionActive;
        var meeting = compact && _viewModel.MeetingDue;
        var watch = compact && _timerViewModel.StopwatchElapsed > TimeSpan.Zero;
        var tray = compact && WorkspaceTray.Count > 0;
        var service = (InboxBubblePopup.IsOpen && InboxBubble.Visibility==Visibility.Visible ? 1:0) +
            (UpdateProgressPopup.IsOpen && UpdateBubble.Visibility==Visibility.Visible ? 1:0);
        var count = service + (tray ? 1 : 0) + (watch ? 1 : 0) + (meeting ? 1 : 0) + (timer ? 1 : 0) + (hasTransfer ? 1 : 0) + (focus ? 1 : 0);
        var size = CompactTimerOrb.Width;
        var layout = ActivityBubbleLayout.Measure(TimerOrbTranslate.X, size, count,
            _viewModel.Settings.StackActivityBubbles, ActivityGroup.IsMouseOver || InboxBubble.IsMouseOver || UpdateBubble.IsMouseOver || _peekId != null || _orbit != null,
            (ActualWidth > 0 ? ActualWidth : CanvasW) / 2 - 28);

        if (hasTransfer)
        {
            var label = $"Transfers · {transfer!.Status}";
            TransferOrb.ToolTip = label;
            AutomationProperties.SetName(TransferOrb, label);
            TransferArc.StrokeDashArray = transfer.IsIndeterminate ? new DoubleCollection { 2, 2 }
                : new DoubleCollection { 35 * Math.PI / 3 * Math.Clamp(transfer.Percent / 100d, 0, 1), 100 };
        }
        if (focus)
        {
            var label = $"Focus · {_viewModel.FocusSessionRemaining} remaining";
            FocusOrb.ToolTip = label;
            AutomationProperties.SetName(FocusOrb, label);
            var duration = _viewModel.Settings.FocusSessionDurationSeconds;
            var remaining = (_viewModel.Settings.FocusSessionEndsAt!.Value - DateTimeOffset.UtcNow).TotalSeconds;
            var fraction = duration > 0 ? Math.Clamp(remaining / duration, 0, 1) : 1;
            FocusArc.StrokeDashArray = new DoubleCollection { 35 * Math.PI / 3 * fraction, 100 };
        }

        // Keep a continuous hover target across the gaps. The timer stays at the leading
        // edge so opening the row never pulls it away from the pointer.
        var changed = layout != _bubbleLayout;
        _bubbleLayout = layout;
        ActivityHitArea.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ActivityHitArea.Width = layout.Span;
        ActivityHitArea.Height = size;
        ActivityHitArea.Margin = CompactTimerOrb.Margin;
        ActivityHitX.X = layout.First + (layout.Span - size) / 2;
        Position(TransferOrb, TransferX, hasTransfer, timer ? 1 : 0);
        int slot = (timer ? 1 : 0) + (hasTransfer ? 1 : 0);
        Position(FocusOrb, FocusX, focus, slot);
        if (focus) slot++;
        Position(MeetingOrb, MeetingX, meeting, slot);
        if (meeting) slot++;
        Position(StopwatchOrb, StopwatchX, watch, slot);
        if (watch) slot++;
        Position(TrayOrb, TrayX, tray, slot);
        if (changed || service>0) RepositionServiceBubbles();

        void Position(FrameworkElement bubble, TranslateTransform transform, bool visible, int index)
        {
            if (!visible) { bubble.Visibility = Visibility.Collapsed; return; }
            bubble.Width = bubble.Height = size;
            bubble.Margin = CompactTimerOrb.Margin;
            var target = layout.Center(index);
            // Leave room for the expanded timer dial on narrow compact presets.
            if (_peekId != null || _orbit != null)
            {
                var half = _orbit == null ? 180 : ActivityWidth/2;
                if (_orbit != bubble) target += Math.Max(0, half + size / 2 + 10 - layout.First);
            }
            if (transform.GetAnimationBaseValue(TranslateTransform.XProperty) is double old && old != target)
            {
                var from = transform.X;
                var animate = bubble.IsVisible && !_viewModel.IsReducedMotion;
                transform.X = target;
                transform.BeginAnimation(TranslateTransform.XProperty, animate
                    ? new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(180))
                    { EasingFunction = IslandMorphEase(true), FillBehavior = FillBehavior.Stop } : null);
            }
            bubble.Visibility = Visibility.Visible;
        }
    }
}
