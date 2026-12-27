using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private Version? _updateNoticeVersion;
    private DispatcherTimer? _updateNoticeTimer;

    public event EventHandler? OpenAppUpdatesRequested;

    internal void ReportUpdateAvailability(Version? version, bool shouldNotify)
    {
        if (version != _updateNoticeVersion)
        {
            _updateNoticeTimer?.Stop();
            _updateNoticeVersion = shouldNotify && !_installingUpdate ? version : null;
            if (_updateNoticeVersion is not null)
            {
                var label = $"v{version!.ToString(3)}";
                UpdateAvailableVersion.Text = label;
                AutomationProperties.SetName(UpdateAvailableButton, $"Update available, {label}");
                if (UpdateAvailablePopup.IsOpen) _updateNoticeTimer?.Start();
            }
        }
        SyncUpdateProgressCard();
    }

    private void ClearUpdateAvailability()
    {
        _updateNoticeVersion = null;
        SyncUpdateProgressCard();
    }

    private void SyncUpdateAvailablePopup()
    {
        if (UpdateAvailablePopup is null) return;
        var show = NotificationHistoryPopup?.IsOpen != true && _updateNoticeVersion is not null && !_offlineSurface && !_installingUpdate && !_settingsWindowOpen &&
            !_hiddenForCapture && !(_viewModel.IsExpanded && _viewModel.ShowQSurface) &&
            _updateConfirmationCancellation is null && CanShowUpdatePopup();
        if (show && !UpdateAvailablePopup.IsOpen)
            UpdateAvailablePopup.CustomPopupPlacementCallback = PlaceUpdateProgressCard;
        UpdateAvailablePopup.IsOpen = show;
        if (!show || _viewModel.IsReducedMotion)
        {
            if (!show) _updateNoticeTimer?.Stop();
            UpdateAvailableButton.BeginAnimation(OpacityProperty, null);
            UpdateAvailableSlide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
        }
    }

    private void UpdateAvailablePopup_Opened(object? sender, EventArgs e)
    {
        ApplyUpdatePopupCaptureAffinity(UpdateAvailableButton);
        AnimateUpdatePopup(UpdateAvailableButton, UpdateAvailableSlide);
        if (_updateNoticeTimer is null)
        {
            _updateNoticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _updateNoticeTimer.Tick += (_, _) =>
            {
                if (!UpdateAvailableButton.IsMouseOver && !UpdateAvailableButton.IsKeyboardFocusWithin)
                    ClearUpdateAvailability();
            };
        }
        _updateNoticeTimer.Start();
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(UpdateAvailableButton)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void UpdateAvailableButton_Click(object sender, RoutedEventArgs e)
    {
        if (_updateNoticeVersion is null) return;
        ClearUpdateAvailability();
        OpenAppUpdatesRequested?.Invoke(this, EventArgs.Empty);
    }
}
