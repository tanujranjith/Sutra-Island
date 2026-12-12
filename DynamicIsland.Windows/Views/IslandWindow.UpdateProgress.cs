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
        _installingUpdate = true;
        _updateConfirmationCancellation?.Cancel();
        _idleTimer.Stop();
        SetDimmed(false);
        System.Windows.Automation.AutomationProperties.SetHelpText(UpdateProgressCard,
            $"Installing Sutra Island {version.ToString(3)}");
        GraphiteDeck.MediaSubtitle.Visibility = Visibility.Collapsed;
        GraphiteDeck.HeaderUpdate.Visibility = Visibility.Visible;
        ReportUpdateProgress(0);

        // Let the dropdown sit beneath the compact Island while Settings is open.
        // Preserve active conversations, timers, and explicitly pinned dashboards.
        _restoreUpdateExpansion = _settingsWindowOpen && _viewModel.IsExpanded &&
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

        var previous = UpdateMeter.Value;
        UpdateMeter.Value = value;
        // Retarget from the painted position rather than queuing a clock per packet.
        UpdateMeter.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
            !_viewModel.IsReducedMotion && UpdateMeter.IsVisible && value > previous && downloading
                ? new DoubleAnimation(previous, value, TimeSpan.FromMilliseconds(115))
                { FillBehavior = FillBehavior.Stop, EasingFunction = IslandMorphEase(true) }
                : null);
    }

    internal void EndUpdateProgress()
    {
        _installingUpdate = false;
        SyncUpdateProgressCard();
        UpdateMeter.BeginAnimation(RangeBase.ValueProperty, null);
        GraphiteDeck.HeaderUpdate.Visibility = Visibility.Collapsed;
        GraphiteDeck.MediaSubtitle.Visibility = Visibility.Visible;
        if (_restoreUpdateExpansion && _settingsWindowOpen && !_viewModel.IsExpanded && !_timerPanelOpen)
            _viewModel.IsExpanded = true;
        _restoreUpdateExpansion = false;
    }

    private void SyncUpdateProgressCard()
    {
        if (UpdateProgressPopup is null) return;
        var show = _installingUpdate && IsLoaded && IsVisible && _viewModel.IsCompact && !_expandAnimating && !_timerPanelOpen &&
            NotifBanner.Visibility != Visibility.Visible && UrgentAlertStrip.Visibility != Visibility.Visible;
        if (show && !UpdateProgressPopup.IsOpen)
            UpdateProgressPopup.CustomPopupPlacementCallback = PlaceUpdateProgressCard;
        UpdateProgressPopup.IsOpen = show;
        if (!show || _viewModel.IsReducedMotion)
        {
            UpdateProgressCard.BeginAnimation(OpacityProperty, null);
            UpdateCardSlide.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }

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
        if (UpdateProgressPopup?.IsOpen != true) return;
        // Popup placement is recalculated when an offset changes, including on native window moves.
        UpdateProgressPopup.HorizontalOffset = UpdateProgressPopup.HorizontalOffset == 0 ? .01 : 0;
    }

    private void UpdateProgressPopup_Opened(object? sender, EventArgs e)
    {
        ApplyUpdateCardWindowStyle();
        var reduced = _viewModel.IsReducedMotion;
        var duration = MainIslandMorphDuration(expanded: true);
        UpdateProgressCard.BeginAnimation(OpacityProperty, reduced ? null :
            new DoubleAnimation(0, 1, duration) { FillBehavior = FillBehavior.Stop });
        UpdateCardSlide.BeginAnimation(TranslateTransform.YProperty, reduced ? null :
            new DoubleAnimation(-5, 0, duration)
            { FillBehavior = FillBehavior.Stop, EasingFunction = IslandMorphEase(true) });
    }

    private void ApplyUpdateCardWindowStyle()
    {
        if (UpdateProgressPopup?.IsOpen != true ||
            PresentationSource.FromVisual(UpdateProgressCard) is not HwndSource source) return;
        var handle = source.Handle;
        var style = Interop.NativeMethods.GetWindowLongPtr(handle, Interop.NativeMethods.GwlExStyle).ToInt64();
        if ((style & Interop.NativeMethods.WsExTransparent) == 0)
            Interop.NativeMethods.SetWindowLongPtr(handle, Interop.NativeMethods.GwlExStyle,
                new nint(style | Interop.NativeMethods.WsExTransparent));
        Interop.NativeMethods.SetWindowDisplayAffinity(handle, _viewModel.Settings.ShowIslandInScreenshots
            ? Interop.NativeMethods.WdaNone : Interop.NativeMethods.WdaExcludeFromCapture);
    }
}
