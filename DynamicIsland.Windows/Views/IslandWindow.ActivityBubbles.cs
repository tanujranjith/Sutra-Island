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

    private async void FocusOrb_Click(object sender, RoutedEventArgs args)
    {
        if (_viewModel.FocusSessionActive && System.Windows.Application.Current is ICommandPaletteHost host)
            await host.OpenCommandPanelAsync("focus");
    }

    private bool _joiningMeeting;
    private async void MeetingActivate(object sender, RoutedEventArgs e)
    {
        if (_joiningMeeting || !_viewModel.MeetingDue || _viewModel.IsExpanded) return;
        _joiningMeeting = true;
        try
        {
            if (e is System.Windows.Input.MouseEventArgs)
            {
                await Task.Delay(180);
                if (!MeetingOrb.IsMouseOver) return;
            }
            if (!_viewModel.IsReducedMotion)
            {
                MeetingX.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(MeetingX.X,0,TimeSpan.FromMilliseconds(235))
                    { EasingFunction=new CubicEase { EasingMode=EasingMode.EaseInOut } });
                await Task.Delay(232);
            }
            if (!_viewModel.MeetingDue || _viewModel.IsExpanded || !MeetingOrb.IsVisible) return;
            _viewModel.IsExpanded = true;
            GraphiteDeck.Open("Meeting");
        }
        finally { MeetingX.BeginAnimation(TranslateTransform.XProperty,null); _joiningMeeting=false; }
    }

    private void UpdateActivityBubbles()
    {
        var transfer = WorkspaceTransfers.FirstOrDefault(t => t.IsBusy);
        var compact = _viewModel.IsCompact && !_timerPanelOpen && !WorkspaceMenuOpen && !_flowOverlayActive;
        var timer = _viewModel.ShowTimerOrb;
        var hasTransfer = compact && transfer != null;
        var focus = compact && _viewModel.FocusSessionActive;
        var meeting = compact && _viewModel.MeetingDue;
        var count = (meeting ? 1 : 0) + (timer ? 1 : 0) + (hasTransfer ? 1 : 0) + (focus ? 1 : 0);
        var size = CompactTimerOrb.Width;
        var layout = ActivityBubbleLayout.Measure(TimerOrbTranslate.X, size, count,
            _viewModel.Settings.StackActivityBubbles, ActivityGroup.IsMouseOver || _peekId != null,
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
        Position(FocusOrb, FocusX, focus, count - (meeting ? 2 : 1));
        if (!_joiningMeeting || !meeting) Position(MeetingOrb, MeetingX, meeting, count - 1);
        if (changed) RepositionUpdateProgressCard();

        void Position(FrameworkElement bubble, TranslateTransform transform, bool visible, int index)
        {
            if (!visible) { bubble.Visibility = Visibility.Collapsed; return; }
            bubble.Width = bubble.Height = size;
            bubble.Margin = CompactTimerOrb.Margin;
            var target = layout.Center(index);
            // Leave room for the expanded timer dial on narrow compact presets.
            if (_peekId != null) target += Math.Max(0, 180 - layout.First - size / 2);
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
