using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using Point = System.Windows.Point;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private void ConfigureInbox()
    {
        InboxBubblePopup.CustomPopupPlacementCallback = (popup, target, offset) =>
        {
            var y = (target.Height - popup.Height) / 2;
            return [
                new(new Point((_inboxX>0 ? target.Width/2+_inboxX-popup.Width/2 : target.Width+8) + offset.X, y), PopupPrimaryAxis.Vertical),
                new(new Point(-popup.Width - 8 - offset.X, y), PopupPrimaryAxis.Vertical)
            ];
        };
        NotificationHistoryPopup.CustomPopupPlacementCallback = (popup, target, offset) =>
            [new(new Point((target.Width - popup.Width) / 2, 0), PopupPrimaryAxis.Horizontal)];
    }

    private void SyncInbox()
    {
        if (InboxBubblePopup is null || NotificationHistoryPopup is null) return;
        if (_hiddenForCapture || !IsVisible || _viewModel.HasUrgentAlert)
            NotificationHistoryPopup.IsOpen = false;
        var show = _viewModel.UnseenCount > 0 && _viewModel.IsCompact &&
            !_viewModel.FocusModeEnabled && !_viewModel.DeferOrdinaryBanners &&
            !_viewModel.ShowBanner && _viewModel.Settings.ShowNotifications &&
            _viewModel.Settings.NotificationHistoryEnabled && !NotificationHistoryPopup.IsOpen &&
            (!UpdateProgressPopup.IsOpen || !UpdateProgressCard.IsVisible) && !UpdateAvailablePopup.IsOpen && CanShowUpdatePopup();
        if (show)
            AutomationProperties.SetName(InboxBubble, $"Open notifications, {_viewModel.UnseenCount} new");
        InboxBubblePopup.IsOpen = show;
        RefreshActivityLayout();
    }

    private void InboxBubble_Opened(object? sender, EventArgs args) => ApplyUpdatePopupCaptureAffinity(InboxBubble);

    private void InboxBubble_Click(object sender, RoutedEventArgs args)
    {
        if (!InboxBubble.IsEnabled) return;
        if (JoinServiceBubble(InboxBubble, ShowHistory)) return;
        if (_viewModel.IsReducedMotion) { ShowHistory(); return; }
        InboxBubble.IsEnabled = false;
        var join = new DoubleAnimation(0, -56, TimeSpan.FromMilliseconds(230))
            { EasingFunction = IslandMorphEase(true) };
        join.Completed += (_, _) =>
        {
            InboxBubblePopup.BeginAnimation(Popup.HorizontalOffsetProperty, null);
            InboxBubble.IsEnabled = true;
            if (InboxBubblePopup.IsOpen) ShowHistory();
        };
        InboxBubblePopup.BeginAnimation(Popup.HorizontalOffsetProperty, join);
    }

    private void Inbox_Opened(object? sender, EventArgs args)
    {
        InboxBubblePopup.IsOpen = false;
        ApplyUpdatePopupCaptureAffinity(InboxCard);
        _viewModel.SetInboxOpen(true);
        if (_viewModel.IsReducedMotion) return;
        var grow = new DoubleAnimation(.64, 1, MainIslandMorphDuration(expanded: true))
            { EasingFunction = IslandMorphEase(true), FillBehavior = FillBehavior.Stop };
        InboxScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, grow);
        InboxScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, grow);
    }

    private void CloseInbox_Click(object sender, RoutedEventArgs args)
    {
        if (_orbit==InboxBubble){_latched=false; MoveTimerPeek(false);}
        else NotificationHistoryPopup.IsOpen=false;
    }

    private void Inbox_Closed(object? sender, EventArgs args)
    {
        _viewModel.SetInboxOpen(false);
        SyncUpdateProgressCard();
    }
}
