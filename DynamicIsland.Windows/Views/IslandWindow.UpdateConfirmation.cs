using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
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

    internal async Task<bool> ShowUpdateConfirmationAsync(string version)
    {
        if (_updateConfirmationPlayed) return false;
        _updateConfirmationPlayed = true;
        using var lifetime = new CancellationTokenSource();
        _updateConfirmationCancellation = lifetime;
        PreviewMouseDown += DismissUpdateConfirmationOnInput;
        var shown = false;
        try
        {
            await Task.Delay(650, lifetime.Token);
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
            if (!reduced) await AnimateUpdateConfirmationAsync(0, 1, 930, lifetime.Token);
            shown = true;
            _log.Info($"Island update confirmation displayed: version={version}, reducedMotion={reduced}.");

            await Task.Delay(3200, lifetime.Token);
            if (!reduced)
            {
                _updateConfirmationClosing = true;
                await AnimateUpdateConfirmationAsync(1, 0, 620, lifetime.Token);
            }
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
        }
    }

    private bool CanShowUpdateConfirmation() => IsVisible && !_hiddenForCapture && !_settingsWindowOpen &&
        !_viewModel.IsExpanded && !_viewModel.CompactVoiceVisible && !_timerPanelOpen &&
        CompactTimerOrb.Visibility != Visibility.Visible && GlassShell.ActualWidth > 0 && GlassShell.ActualHeight > 0;

    private void DismissUpdateConfirmationOnInput(object sender, MouseButtonEventArgs args) =>
        _updateConfirmationCancellation?.Cancel();

    private async Task AnimateUpdateConfirmationAsync(double from, double to, int duration, CancellationToken token)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var motion = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(duration));
        motion.Completed += (_, _) => completed.TrySetResult();
        BeginAnimation(UpdateConfirmationProgressProperty, motion);
        await completed.Task.WaitAsync(token);
    }

    private void RenderUpdateConfirmation(double timeline)
    {
        var shell = UpdateEase(timeline / (_updateConfirmationClosing ? 1d : .86));
        UpdateConfirmation.SetRevealProgress(shell);
        UpdateConfirmationOffset.X = _updateConfirmationShift.X * shell;
        UpdateConfirmationOffset.Y = _updateConfirmationShift.Y * shell;
        UpdateConfirmation.Opacity = UpdateEase(timeline / .34);
        UpdateConfirmationGlow.Opacity = .30 * shell;
        UpdateConfirmationContent.Opacity = UpdateEase((timeline - .31) / (_updateConfirmationClosing ? .36 : .52));
        var check = _updateConfirmationClosing ? 1d : UpdateEase((timeline - .60) / .40);
        UpdateConfirmationRing.Opacity = check;
        UpdateConfirmationCheck.Opacity = check > 0 ? 1d : 0d;
        UpdateConfirmationCheck.StrokeDashOffset = 12 * (1 - check);
    }

    private static double UpdateEase(double value)
    {
        var p = Math.Clamp(value, 0d, 1d);
        return p * p * (3 - 2 * p);
    }
}
