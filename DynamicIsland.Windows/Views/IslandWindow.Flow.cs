using System.Windows;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Services.Flow;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Views;

/// <summary>Sutra Flow presentation: the shell grows from listening dots into a draft review.</summary>
public partial class IslandWindow
{
    private FlowController? _flow;
    private System.Windows.Controls.Primitives.Popup? _gptNotice;
    internal async void ShowGptNotice(string message)
    {
        if (_gptNotice != null) _gptNotice.IsOpen = false;
        if (!IsVisible) return;
        var card = new System.Windows.Controls.Border
        {
            Background = System.Windows.Media.Brushes.Black, CornerRadius = new CornerRadius(20),
            BorderBrush = System.Windows.Media.Brushes.DimGray, BorderThickness = new Thickness(1),
            Padding = new Thickness(18,10,18,10),
            Child = new System.Windows.Controls.TextBlock { Text = message, FontSize = 14,
                Foreground = System.Windows.Media.Brushes.White }
        };
        var popup = _gptNotice = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = GlassShell, Placement = System.Windows.Controls.Primitives.PlacementMode.Center,
            VerticalOffset = GlassShell.VisibleSize.Height/2 + 32, AllowsTransparency = true,
            IsHitTestVisible = false, Child = card, IsOpen = true
        };
        if (!_viewModel.IsReducedMotion) SurfaceMotion.Enter(card,_viewModel.Settings.AnimationIntensity);
        await Task.Delay(3200);
        popup.IsOpen = false;
        if (_gptNotice == popup) _gptNotice = null;
    }

    public void AttachFlow(FlowController flow)
    {
        _flow = flow;
        FlowDots.Attach(flow);
        HookFlowSurface();
        flow.PresentationChanged += PresentFlowSurface;
        flow.StatusChanged += (_, status) => ShowFlow(status);
        flow.HeldTextChanged += (_, _) =>
        {
            if (!flow.HasHeldText) FlowRecoveryHint.Visibility = Visibility.Collapsed;
            FlowCopyMenu.Visibility = FlowCopyDivider.Visibility = flow.HasHeldText ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private void FlowCopyMenu_Click(object sender, RoutedEventArgs e)
    {
        if (_flow is { HasHeldText: true } && !_flow.CopyHeldText())
            System.Windows.MessageBox.Show("The clipboard is busy. Your dictation is still available to copy.", "Sutra Flow",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>Voice mode for Sutra Assistant: the composer gives way to the dots while a voice turn runs.</summary>
    public void AttachAssistantVoiceDots(Func<float> level)
    {
        QVoiceDots.LevelSource = level;
        CompactVoice.LevelSource = level;
        if (DataContext is not IslandViewModel vm) return;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(IslandViewModel.VoiceState) or null) Dispatcher.BeginInvoke(() => ShowAssistantVoice(vm.VoiceState));
        };
    }

    private void ShowAssistantVoice(DynamicIsland.Q.Core.AssistantVoiceState state)
    {
        var dots = state switch
        {
            DynamicIsland.Q.Core.AssistantVoiceState.Listening => FlowState.Listening,
            DynamicIsland.Q.Core.AssistantVoiceState.Thinking => FlowState.Polishing,
            DynamicIsland.Q.Core.AssistantVoiceState.Speaking => FlowState.Released,
            _ => FlowState.Idle,
        };
        QVoiceDots.ReducedMotion = (DataContext as IslandViewModel)?.IsReducedMotion ?? false;
        QVoiceDots.SetState(dots);
        var voice = dots != FlowState.Idle;
        var changed = voice != (QVoiceDots.Visibility == Visibility.Visible);
        QVoiceDots.Visibility = voice ? Visibility.Visible : Visibility.Collapsed;
        QComposer.Visibility = voice ? Visibility.Collapsed : Visibility.Visible;
        if (changed && _viewModel.ShowQSurface && _viewModel.IsExpanded)
            SurfaceMotion.Enter(voice ? QVoiceDots : QComposer, _viewModel.Settings.AnimationIntensity);
    }

    private void ShowFlow(FlowStatus status)
    {
        var reduced = (DataContext as IslandViewModel)?.IsReducedMotion ?? false;
        FlowDots.ReducedMotion = reduced;
        FlowRecoveryHint.Visibility = status.HasUndeliveredText && _flow?.HasHeldText == true &&
            GlassShell.VisibleSize.Width >= 155 ? Visibility.Visible : Visibility.Collapsed;
        FlowOverlay.ToolTip = string.IsNullOrEmpty(status.Detail) ? null : status.Detail;
        FlowCreatorLabel.Visibility = _flow?.CreatorMode == true && status.State is FlowState.Listening or FlowState.Released or FlowState.Polishing
            ? Visibility.Visible : Visibility.Collapsed;
        AutomationPropertiesHelper.SetName(FlowOverlay, status.State switch
        {
            FlowState.Listening => "Sutra Flow listening",
            FlowState.Polishing => "Sutra Flow polishing",
            FlowState.Copied => status.Detail,
            FlowState.Pasted => $"Sutra Flow pasted {status.Detail}",
            FlowState.Error => "Sutra Flow: " + status.Detail + (status.HasUndeliveredText ? ". Right-click to copy." : ""),
            _ => "Sutra Flow",
        });

        var entering = status.State != FlowState.Idle;
        if (entering) FlowDots.SetState(status.State);
        AnimateFlowOverlay(entering, reduced);
        PresentFlowSurface();
    }

    private void RefreshFlowMotion()
    {
        var reduced = _viewModel.IsReducedMotion;
        FlowDots.ReducedMotion = QVoiceDots.ReducedMotion = reduced;
        if (reduced && FlowOverlay.IsVisible) AnimateFlowOverlay(_flowOverlayActive, true);
    }

    private void AnimateFlowOverlay(bool entering, bool reduced)
    {
        if (_flowOverlayActive == entering && !reduced) return;
        _flowOverlayActive = entering;
        var generation = ++_flowAnimationGeneration;
        var visible = FlowOverlay.Visibility == Visibility.Visible;
        var opacity = visible ? FlowOverlay.Opacity : 0;
        var scale = visible ? FlowDotsScale.ScaleX : .87;
        if (entering) FlowOverlay.Visibility = Visibility.Visible;
        FlowOverlay.Opacity = entering ? 1 : 0;
        FlowDotsScale.ScaleX = FlowDotsScale.ScaleY = entering ? 1 : .93;
        void Settle()
        {
            if (generation != _flowAnimationGeneration) return;
            FlowOverlay.BeginAnimation(OpacityProperty, null);
            FlowDotsScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, null);
            FlowDotsScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, null);
            if (entering) return;
            FlowOverlay.Visibility = Visibility.Collapsed;
            FlowDots.SetState(FlowState.Idle);
        }

        if (reduced || (!entering && !visible)) { Settle(); return; }
        var expressive = _viewModel.Settings.AnimationIntensity == Models.AnimationIntensity.Expressive;
        var duration = TimeSpan.FromMilliseconds(entering ? (expressive ? 315 : 245) : 165);
        var ease = IslandMorphEase(entering);
        var fade = new DoubleAnimation(opacity, entering ? 1 : 0, entering ? duration * .6 : duration)
            { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        var zoom = new DoubleAnimation(scale, entering ? 1 : .93, duration)
            { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        var vertical = zoom.Clone();
        vertical.Completed += (_, _) => Settle();
        FlowOverlay.BeginAnimation(OpacityProperty, fade);
        FlowDotsScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, zoom);
        FlowDotsScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, vertical);
    }

    private bool _flowOverlayActive;
    private int _flowAnimationGeneration;

    private static class AutomationPropertiesHelper
    {
        public static void SetName(DependencyObject element, string name) =>
            System.Windows.Automation.AutomationProperties.SetName(element, name);
    }
}
