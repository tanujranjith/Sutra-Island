using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private bool _installingUpdate;
    private bool _restoreUpdateExpansion;

    internal void BeginUpdateProgress(Version version)
    {
        UpdateRoot.DataContext = _viewModel;
        UpdateDetail.Text = $"Sutra Island {version.ToString(3)}";
        _installingUpdate = true;
        CloseWorkspaceMenu();
        ClearUpdateAvailability();
        _updateConfirmationCancellation?.Cancel();
        _idleTimer.Stop();
        SetDimmed(false);
        System.Windows.Automation.AutomationProperties.SetHelpText(UpdateProgressCard,
            $"Installing Sutra Island {version.ToString(3)}");
        GraphiteDeck.HeaderUpdate.Visibility = Visibility.Visible;
        ReportUpdateProgress(0);

        // Preserve active conversations, timers, and explicitly pinned dashboards.
        _restoreUpdateExpansion |= _settingsWindowOpen && _viewModel.IsExpanded &&
            !_viewModel.Settings.AlwaysExpanded && !_viewModel.ShowQSurface && !_timerPanelOpen;
        if (_restoreUpdateExpansion) _viewModel.IsExpanded = false;
        SyncUpdateProgressCard();
    }

    internal void ReportUpdateProgress(int percent, bool restarting = false)
    {
        if (!_installingUpdate) return;
        var value = restarting ? 100 : Math.Clamp(percent, 0, 100);
        var downloading = value < 100;
        UpdateStageGlyph.Text = restarting ? "\uE72C" : downloading ? "\uE896" : "\uEA18";
        UpdateStageLabel.Text = restarting ? "Restarting" : downloading ? "Downloading update" : "Verifying";
        UpdatePercent.Text = downloading ? $"{value}%" : "";
        GraphiteDeck.HeaderUpdateLabel.Text = downloading ? $"Updating  {value}%" : UpdateStageLabel.Text;
        GraphiteDeck.HeaderUpdateMeter.Value = value;

        UpdateActions.Visibility = Visibility.Collapsed;
        SetUpdateAccent(value, System.Windows.Media.Brushes.LightSkyBlue);
        var previous = UpdateMeter.Value;
        UpdateMeter.Value = value;
        // Retarget from the painted position rather than queuing a clock per packet.
        UpdateMeter.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
            !_viewModel.IsReducedMotion && UpdateMeter.IsVisible && value > previous && downloading
                ? new DoubleAnimation(previous, value, TimeSpan.FromMilliseconds(115))
                { FillBehavior = FillBehavior.Stop, EasingFunction = IslandMorphEase(true) }
                : null);
    }

    internal event RoutedEventHandler? UpdateActionRequested;

    private void SetUpdateAccent(int value, System.Windows.Media.Brush accent)
    {
        UpdateBubbleGlyph.Text = UpdateStageGlyph.Text;
        UpdateBubbleGlyph.Foreground = UpdateStageGlyph.Foreground = UpdatePercent.Foreground =
            UpdateMeter.Foreground = UpdateArc.Stroke = accent;
        UpdateArc.StrokeDashArray = new DoubleCollection { 14 * Math.PI * value / 100, 100 };
        var label = $"{UpdateStageLabel.Text} {UpdatePercent.Text}".Trim();
        UpdateBubble.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(UpdateBubble, label);
    }

    internal void ShowUpdateResult(bool ready)
    {
        if (!_installingUpdate) return;
        UpdateMeter.BeginAnimation(RangeBase.ValueProperty, null);
        if (ready) UpdateMeter.Value = 100;
        UpdateStageGlyph.Text = ready ? "\uE73E" : "\uE7BA";
        UpdateStageLabel.Text = ready ? "Ready to restart" : "Update interrupted";
        UpdateDetail.Text = ready ? "Restart Sutra Island to finish." : "Your current version is still installed.";
        UpdatePercent.Text = $"{UpdateMeter.Value:0}%";
        GraphiteDeck.HeaderUpdateLabel.Text = UpdateStageLabel.Text;
        GraphiteDeck.HeaderUpdateMeter.Value = UpdateMeter.Value;
        UpdateActions.Visibility = Visibility.Visible;
        UpdatePrimary.Content = ready ? "Restart Island" : "Retry";
        if (JoinedService.Child == UpdateProgressCard)
        {
            FitJoinedService();
            PaintTimerPeek((double)GetValue(PeekClockProperty));
        }
        SetUpdateAccent((int)UpdateMeter.Value, ready ? System.Windows.Media.Brushes.Aquamarine : System.Windows.Media.Brushes.Orange);
    }

    private void UpdatePrimary_Click(object sender, RoutedEventArgs e) => UpdateActionRequested?.Invoke(this, e);
    private void UpdateLater_Click(object sender, RoutedEventArgs e) => EndUpdateProgress();
    private void CollapseUpdate_Click(object sender, RoutedEventArgs e) => CollapseUpdate();

    private void CollapseUpdate()
    {
        if (_orbit==UpdateBubble) { _latched=false; MoveTimerPeek(false);return; }
        UpdateProgressCard.Visibility = Visibility.Collapsed;
        UpdateBubble.Visibility = Visibility.Visible;
        RepositionUpdateProgressCard();
    }

    private void UpdateBubble_Click(object sender, RoutedEventArgs e)
    {
        if (!UpdateBubble.IsEnabled) return;
        void Expand()
        {
            UpdateProgressPopup.BeginAnimation(Popup.HorizontalOffsetProperty, null);
            UpdateBubble.IsEnabled = true;
            if (!UpdateProgressPopup.IsOpen) return;
            UpdateBubble.Visibility = Visibility.Collapsed;
            UpdateProgressCard.Visibility = Visibility.Visible;
            RepositionUpdateProgressCard();
            AnimateUpdatePopup(UpdateProgressCard, UpdateCardSlide);
            if (!_viewModel.IsReducedMotion)
            {
                var scale = new ScaleTransform();
                UpdateRoot.RenderTransformOrigin = new Point(.5, 0);
                UpdateRoot.RenderTransform = scale;
                var grow = new DoubleAnimation(.65, 1, MainIslandMorphDuration(expanded: true))
                    { EasingFunction = IslandMorphEase(true), FillBehavior = FillBehavior.Stop };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            }
        }
        if (JoinServiceBubble(UpdateBubble, Expand)) return;
        if (_viewModel.IsReducedMotion) { Expand(); return; }
        UpdateBubble.IsEnabled = false;
        var join = new DoubleAnimation(0, -54, TimeSpan.FromMilliseconds(210))
            { EasingFunction = IslandMorphEase(true) };
        join.Completed += (_, _) => Expand();
        UpdateProgressPopup.BeginAnimation(Popup.HorizontalOffsetProperty, join);
    }

    private CustomPopupPlacement[] PlaceUpdateShelf(Size popup, Size target, Point offset)
    {
        if (_orbit!=UpdateBubble && UpdateProgressCard.Visibility == Visibility.Visible)
            return [new(new Point((target.Width - popup.Width) / 2, 0), PopupPrimaryAxis.Horizontal)];
        var y = (target.Height - popup.Height) / 2;
        return [
            new(new Point(ServiceLeft(target.Width,popup.Width) + offset.X, y), PopupPrimaryAxis.Vertical),
            new(new Point(-popup.Width - 8 - offset.X, y), PopupPrimaryAxis.Vertical)
        ];
    }

    internal void EndUpdateProgress()
    {
        _installingUpdate = false;
        CollapseUpdate();
        SyncUpdateProgressCard();
        UpdateMeter.BeginAnimation(RangeBase.ValueProperty, null);
        GraphiteDeck.HeaderUpdate.Visibility = Visibility.Collapsed;
        if (_restoreUpdateExpansion && _settingsWindowOpen && !_viewModel.IsExpanded && !_timerPanelOpen)
            _viewModel.IsExpanded = true;
        _restoreUpdateExpansion = false;
    }

    private void SyncUpdateProgressCard()
    {
        if (UpdateProgressPopup is null) return;
        SelectRecoverySurface();
        var show = NotificationHistoryPopup?.IsOpen != true && (_installingUpdate || (_offlineSurface && !_viewModel.FocusModeEnabled))
            && _viewModel.IsCompact && CanShowUpdatePopup();
        if (show && !UpdateProgressPopup.IsOpen)
            UpdateProgressPopup.CustomPopupPlacementCallback = PlaceUpdateShelf;
        if (!show && _orbit==UpdateBubble) EndActivity();
        UpdateProgressPopup.IsOpen = show;
        if (!show || _viewModel.IsReducedMotion)
        {
            UpdateProgressCard.BeginAnimation(OpacityProperty, null);
            UpdateCardSlide.BeginAnimation(TranslateTransform.YProperty, null);
        }
        SyncUpdateAvailablePopup();
        SyncInbox();
    }

    private bool CanShowUpdatePopup() => MarkupHost?.Child==null && _peekId == null && IsLoaded && IsVisible && !_hiddenForCapture && !_expandAnimating && !WorkspaceMenuOpen &&
        !_timerPanelOpen && NotifBanner.Visibility != Visibility.Visible && UrgentAlertStrip.Visibility != Visibility.Visible;

    private static CustomPopupPlacement[] PlaceUpdateProgressCard(Size popup, Size target, Point offset)
    {
        var center = (target.Width - popup.Width) / 2;
        const double gap = 8;
        // WPF fits the popup to the monitor. Prefer below, with an above option near the bottom edge.
        return
        [
            new(new Point(center, target.Height + gap), PopupPrimaryAxis.Horizontal),
            new(new Point(center, -popup.Height - gap), PopupPrimaryAxis.Horizontal)
        ];
    }

    private void RepositionUpdateProgressCard()
    {
        // Popup placement is recalculated when an offset changes, including on native window moves.
        if (UpdateProgressPopup?.IsOpen == true)
            UpdateProgressPopup.HorizontalOffset = UpdateProgressPopup.HorizontalOffset == 0 ? .01 : 0;
        if (InboxBubblePopup?.IsOpen == true)
            InboxBubblePopup.HorizontalOffset = InboxBubblePopup.HorizontalOffset == 0 ? .01 : 0;
        if (NotificationHistoryPopup?.IsOpen == true)
            NotificationHistoryPopup.HorizontalOffset = NotificationHistoryPopup.HorizontalOffset == 0 ? .01 : 0;
        if (UpdateAvailablePopup?.IsOpen == true)
            UpdateAvailablePopup.HorizontalOffset = UpdateAvailablePopup.HorizontalOffset == 0 ? .01 : 0;
    }

    private void UpdateProgressPopup_Opened(object? sender, EventArgs e)
    {
        ApplyUpdateCardWindowStyle();
        AnimateUpdatePopup(UpdateProgressCard, UpdateCardSlide);
    }

    private void AnimateUpdatePopup(FrameworkElement content, TranslateTransform slide)
    {
        var reduced = _viewModel.IsReducedMotion;
        var duration = MainIslandMorphDuration(expanded: true);
        content.BeginAnimation(OpacityProperty, reduced ? null :
            new DoubleAnimation(0, 1, duration) { FillBehavior = FillBehavior.Stop });
        slide.BeginAnimation(TranslateTransform.YProperty, reduced ? null :
            new DoubleAnimation(-5, 0, duration)
            { FillBehavior = FillBehavior.Stop, EasingFunction = IslandMorphEase(true) });
    }

    private void ApplyUpdateCardWindowStyle()
    {
        if (InboxBubblePopup?.IsOpen == true) ApplyUpdatePopupCaptureAffinity(InboxBubble);
        if (NotificationHistoryPopup?.IsOpen == true) ApplyUpdatePopupCaptureAffinity(InboxCard);
        if (UpdateAvailablePopup?.IsOpen == true) ApplyUpdatePopupCaptureAffinity(UpdateAvailableButton);
        if (UpdateProgressPopup?.IsOpen == true) ApplyUpdatePopupCaptureAffinity(UpdateRoot);
    }

    // Independent WPF popups have their own HWND. Raising the transparent
    // Island alone can put it ahead of the bell, even with a higher XAML ZIndex.
    private void RaiseActivityPopups()
    {
        if (!_sourceReady || !IsVisible || _settingsWindowOpen) return;
        Raise(UpdateAvailablePopup);
        Raise(UpdateProgressPopup);
        Raise(InboxBubblePopup);
        Raise(NotificationHistoryPopup);

        void Raise(Popup popup)
        {
            if (popup is not { IsOpen: true, Child: { IsVisible: true } child } ||
                PresentationSource.FromVisual(child) is not HwndSource { IsDisposed: false } source ||
                source.Handle == 0 || source == PresentationSource.FromVisual(this)) return;
            Interop.NativeMethods.SetWindowPos(source.Handle,
                Topmost ? Interop.NativeMethods.HwndTopmost : nint.Zero, 0, 0, 0, 0,
                Interop.NativeMethods.SwpNoMove | Interop.NativeMethods.SwpNoSize |
                Interop.NativeMethods.SwpNoActivate | 0x0200); // SWP_NOOWNERZORDER
        }
    }

    private void ApplyUpdatePopupCaptureAffinity(Visual content)
    {
        if (PresentationSource.FromVisual(content) is HwndSource source)
            Interop.NativeMethods.SetWindowDisplayAffinity(source.Handle, _viewModel.Settings.ShowIslandInScreenshots
                ? Interop.NativeMethods.WdaNone : Interop.NativeMethods.WdaExcludeFromCapture);
        RaiseActivityPopups();
    }
}
