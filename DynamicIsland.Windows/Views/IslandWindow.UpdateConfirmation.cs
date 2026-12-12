using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Visibility = System.Windows.Visibility;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private static readonly DependencyProperty UpdateConfirmationProgressProperty = DependencyProperty.Register(
        "UpdateConfirmationProgress", typeof(double), typeof(IslandWindow),
        new PropertyMetadata(0d, (owner, args) => ((IslandWindow)owner).RenderUpdateConfirmation((double)args.NewValue)));

    private CancellationTokenSource? _updateConfirmationCancellation;
    private bool _updateConfirmationPlayed;
    private bool _updateConfirmationClosing;
    private Vector _updateConfirmationShift;
    internal Task UpdateConfirmationOpening { get; private set; } = Task.CompletedTask;

    internal async Task<bool> ShowUpdateConfirmationAsync(string version)
    {
        if (_updateConfirmationPlayed) return false;
        _updateConfirmationPlayed = true;
        using var lifetime = new CancellationTokenSource();
        _updateConfirmationCancellation = lifetime;
        SyncUpdateAvailablePopup();
        PreviewMouseDown += DismissUpdateConfirmationOnInput;
        var shown = false;
        try
        {
            // The only prerequisite is the compact shell's first layout. On a warm
            // window the animation can begin in the same dispatcher turn.
            if (!_initialLayoutStabilized) await Dispatcher.Yield(DispatcherPriority.Loaded);
            lifetime.Token.ThrowIfCancellationRequested();
            if (!CanShowUpdateConfirmation()) return false;

            var shell = GlassShell.RenderSize;
            var center = GlassShell.PointToScreen(new Point(shell.Width / 2, shell.Height / 2));
            var display = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)center.X, (int)center.Y));
            var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var bounds = Rect.Transform(new Rect(display.Bounds.X, display.Bounds.Y, display.Bounds.Width, display.Bounds.Height), transform);
            var size = new Size(Math.Min(Math.Max(344, shell.Width), Math.Min(ActualWidth, bounds.Width)),
                Math.Min(Math.Max(86, shell.Height), Math.Min(ActualHeight - GlassShell.Margin.Top, bounds.Height)));
            if (size.Width < 265 || size.Height < 70) return false;

            var anchor = PaletteAnchorBounds;
            var left = anchor.Left + (anchor.Width - size.Width) / 2;
            _updateConfirmationShift = new Vector(Math.Clamp(left, bounds.Left, bounds.Right - size.Width) - left,
                Math.Clamp(anchor.Top, bounds.Top, bounds.Bottom - size.Height) - anchor.Top);
            UpdateConfirmationVersion.Text = $"You're now on v{version}";
            UpdateConfirmation.Width = size.Width;
            UpdateConfirmation.Height = size.Height;
            UpdateConfirmation.BeginReveal(shell, size);
            _updateConfirmationClosing = false;
            var reduced = _viewModel.IsReducedMotion;
            RenderUpdateConfirmation(reduced ? 1d : 0d);
            UpdateConfirmation.Visibility = Visibility.Visible;
            // Interacting with a visible confirmation dismisses it. Don't replace
            // it with a second notification if the reveal is still in progress.
            shown = true;
            if (!reduced) await AnimateUpdateConfirmationAsync(opening: true, lifetime.Token);
            _log.Info($"Island update confirmation displayed: version={version}, reducedMotion={reduced}.");

            await Task.Delay(reduced ? 3200 : 1800, lifetime.Token);
            if (!reduced && !_viewModel.IsReducedMotion)
                await AnimateUpdateConfirmationAsync(opening: false, lifetime.Token);
            return true;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return shown; }
        finally
        {
            PreviewMouseDown -= DismissUpdateConfirmationOnInput;
            UpdateConfirmation.Visibility = Visibility.Collapsed;
            BeginAnimation(UpdateConfirmationProgressProperty, null);
            UpdateConfirmation.EndReveal();
            _updateConfirmationCancellation = null;
            SyncUpdateAvailablePopup();
        }
    }

    private bool CanShowUpdateConfirmation() => IsVisible && !_hiddenForCapture && !_settingsWindowOpen && !_installingUpdate &&
        !_viewModel.IsExpanded && !_viewModel.CompactVoiceVisible && !_timerPanelOpen &&
        CompactTimerOrb.Visibility != Visibility.Visible && GlassShell.ActualWidth > 0 && GlassShell.ActualHeight > 0;

    private void DismissUpdateConfirmationOnInput(object sender, MouseButtonEventArgs args) =>
        _updateConfirmationCancellation?.Cancel();

    private async Task AnimateUpdateConfirmationAsync(bool opening, CancellationToken token)
    {
        _updateConfirmationClosing = !opening;
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (opening) UpdateConfirmationOpening = completed.Task;
        var motion = new DoubleAnimation(opening ? 0 : 1, opening ? 1 : 0, MainIslandMorphDuration(opening));
        motion.Completed += (_, _) => completed.TrySetResult();
        try
        {
            BeginAnimation(UpdateConfirmationProgressProperty, motion);
            await completed.Task.WaitAsync(token);
        }
        finally
        {
            // If input dismisses the overlay, the animation clock is removed and
            // Completed may never fire. Release any pending startup work as well.
            completed.TrySetResult();
        }
    }

    private void RenderUpdateConfirmation(double timeline)
    {
        var (shell, opacity, content, check) = IslandMotion.UpdateConfirmation(timeline, _updateConfirmationClosing);
        UpdateConfirmation.SetRevealProgress(shell);
        UpdateConfirmationOffset.X = _updateConfirmationShift.X * shell;
        UpdateConfirmationOffset.Y = _updateConfirmationShift.Y * shell;
        UpdateConfirmation.Opacity = opacity;
        UpdateConfirmationGlow.Opacity = .30 * shell;
        UpdateConfirmationContent.Opacity = content;
        UpdateConfirmationRing.Opacity = check;
        UpdateConfirmationCheck.Opacity = check > 0 ? 1d : 0d;
        UpdateConfirmationCheck.StrokeDashOffset = 12 * (1 - check);
    }
}
