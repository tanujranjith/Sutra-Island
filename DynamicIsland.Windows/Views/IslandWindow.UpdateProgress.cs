using System.Windows;
using System.Windows.Media.Animation;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private bool _installingUpdate;
    private bool _restoreUpdateExpansion;

    internal void BeginUpdateProgress(Version version)
    {
        _installingUpdate = true;
        RefreshWorkspaceGlance();
        _updateConfirmationCancellation?.Cancel();
        _idleTimer.Stop();
        SetDimmed(false);
        CompactUpdateContent.ToolTip = $"Installing Sutra Island {version.ToString(3)}";
        GraphiteDeck.MediaSubtitle.Visibility = Visibility.Collapsed;
        GraphiteDeck.HeaderUpdate.Visibility = Visibility.Visible;
        ReportUpdateProgress(0);

        // Settings normally pins the dashboard open. Give this download the compact
        // slot without dismissing an active conversation, timer or pinned dashboard.
        _restoreUpdateExpansion = _settingsWindowOpen && _viewModel.IsExpanded &&
            !_viewModel.Settings.AlwaysExpanded && !_viewModel.ShowQSurface && !_timerPanelOpen;
        if (_restoreUpdateExpansion) _viewModel.IsExpanded = false;
        else ApplyLayout(animate: true);
    }

    internal void ReportUpdateProgress(int percent, bool restarting = false)
    {
        if (!_installingUpdate) return;
        var value = restarting ? 100 : Math.Clamp(percent, 0, 100);
        var downloading = value < 100;
        UpdateStageGlyph.Text = restarting ? "\uE72C" : downloading ? "\uE896" : "\uEA18";
        UpdateStageLabel.Text = restarting ? "Restarting" : downloading ? "Updating" : "Verifying";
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
        RefreshWorkspaceGlance();
        UpdateMeter.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
        GraphiteDeck.HeaderUpdate.Visibility = Visibility.Collapsed;
        GraphiteDeck.MediaSubtitle.Visibility = Visibility.Visible;
        if (_restoreUpdateExpansion && _settingsWindowOpen && !_viewModel.IsExpanded && !_timerPanelOpen)
            _viewModel.IsExpanded = true;
        else ApplyLayout(animate: true);
        _restoreUpdateExpansion = false;
    }
}
