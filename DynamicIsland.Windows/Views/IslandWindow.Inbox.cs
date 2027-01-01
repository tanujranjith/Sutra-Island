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
        var grouped = new System.Windows.Data.ListCollectionView(_viewModel.NotificationHistory);
        grouped.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription("App"));
        InboxGroups.ItemsSource = grouped;
        InboxGroups.AddHandler(System.Windows.Controls.Expander.ExpandedEvent, new RoutedEventHandler(ResizeInbox));
        InboxGroups.AddHandler(System.Windows.Controls.Expander.CollapsedEvent, new RoutedEventHandler(ResizeInbox));
        _viewModel.NotificationHistory.CollectionChanged += (_, _) => QueueInboxResize();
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

    private void ResizeInbox(object sender, RoutedEventArgs e) => QueueInboxResize();

    private void QueueInboxResize()
    {
        if (JoinedService.Child != InboxCard) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (JoinedService.Child != InboxCard) return;
            FitJoinedService();
            PaintTimerPeek((double)GetValue(PeekClockProperty));
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void SyncInbox()
    {
        if (InboxBubblePopup is null || NotificationHistoryPopup is null) return;
        if (_hiddenForCapture || !IsVisible || _viewModel.HasUrgentAlert)
            NotificationHistoryPopup.IsOpen = false;
        var show = _viewModel.UnseenCount > 0 && _viewModel.IsCompact &&
            !_viewModel.FocusModeEnabled && !_viewModel.SuppressOrdinaryBanners && _orbit != InboxBubble &&
            // Focus or capture on a visible bell must not remove its own click target.
            (!_viewModel.InteractionProtected || InboxBubblePopup.IsOpen) &&
            !_viewModel.ShowBanner && _viewModel.Settings.ShowNotifications &&
            _viewModel.Settings.NotificationHistoryEnabled && !NotificationHistoryPopup.IsOpen &&
            (!UpdateProgressPopup.IsOpen || !UpdateProgressCard.IsVisible || _orbit==UpdateBubble) && CanShowUpdatePopup();
        if (show)
            AutomationProperties.SetName(InboxBubble, $"Open notifications, {_viewModel.UnseenCount} new");
        InboxBubblePopup.IsOpen = show;
        RefreshActivityLayout();
    }

    private void InboxBubble_Opened(object? sender, EventArgs args) => ApplyUpdatePopupCaptureAffinity(InboxBubble);

    private void InboxBubble_Press(object sender, System.Windows.Input.MouseButtonEventArgs args)
    {
        // The bell is in a separate HWND. Take the press before Button captures
        // the pointer and the activity fan can move out from under the release.
        args.Handled = true;
        InboxBubble_Click(sender, args);
    }

    private async void InboxBubble_Click(object sender, RoutedEventArgs args)
    {
        if (!InboxBubble.IsEnabled || _orbit == InboxBubble || NotificationHistoryPopup.IsOpen) return;
        _viewModel.OpenNotificationHistoryCommand.Execute(null);
        InboxScroller.ScrollToTop();
        if (!JoinServiceBubble(InboxBubble, ShowHistory))
        {
            // A repositioned or closed popup must not cancel an accepted click.
            if (!_hiddenForCapture && IsVisible && !_viewModel.HasUrgentAlert) ShowHistory();
            return;
        }
        InboxBubblePopup.IsOpen = false;
        if (_viewModel.IsReducedMotion) return;
        var version = _orbitVersion;
        await Task.Delay(TimeSpan.FromMilliseconds(JoinTime + GrowTime + 250));
        if (_orbitVersion != version || _orbit != InboxBubble || !_peekOpening || !IsVisible ||
            _hiddenForCapture || _viewModel.HasUrgentAlert) return;
        if (InboxCard.IsVisible && JoinedService.IsHitTestVisible && JoinedService.Opacity > .95 &&
            InboxCard.ActualHeight > 0 && _viewModel.InboxOpen) return;
        // Recover if the animation clock never delivered the final frame.
        EndActivity();
        ShowHistory();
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
