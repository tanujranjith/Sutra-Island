using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using Forms = System.Windows.Forms;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private readonly DispatcherTimer _edgeWatch = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private long _edgeStart, _peekUntil, _levelUntil;
    private int _revealRevision;
    private string? _track;
    private (int Percent, bool Muted)? _audioLevel;
    private bool PointMotion => !_viewModel.IsReducedMotion && SystemParameters.ClientAreaAnimation;

    private void WatchFullscreenEdge()
    {
        if (_hiddenForCapture || _flowOverlayActive || _settingsWindowOpen || !_sourceReady) return;
        var now = Environment.TickCount64;
        if (_levelUntil != 0 && now >= _levelUntil) HideLevel();
        var screen = Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).Bounds;
        var pt = Forms.Cursor.Position;
        var clip = Forms.Cursor.Clip;
        var atEdge = clip.Contains(screen) && pt.Y >= screen.Top && pt.Y < screen.Top + 4
            && Math.Abs(pt.X - screen.Left - screen.Width / 2) < 76;
        if (!atEdge) _edgeStart = 0;
        else if (_edgeStart == 0) _edgeStart = now;
        else if (now - _edgeStart >= 300)
        {
            if (_hiddenForFullscreen) RevealForGame();
            _peekUntil = now + 1050;
        }
        if (_hiddenForFullscreen || _viewModel.IsExpanded || _timerPanelOpen || _viewModel.InteractionProtected) return;
        if (IsMouseOver && _levelUntil == 0) _peekUntil = now + 450;
        if (now >= Math.Max(_peekUntil, _levelUntil)) CollapseForGame();
    }

    private async void CollapseForGame()
    {
        var revision = ++_revealRevision;
        _hiddenForFullscreen = true;
        await PlayPointMotion(false);
        if (revision == _revealRevision && _hiddenForFullscreen) Visibility = Visibility.Hidden;
    }

    private void RevealForGame()
    {
        ++_revealRevision;
        _hiddenForFullscreen = false;
        Visibility = Visibility.Visible;
        SetDimmed(false);
        _ = PlayPointMotion(true);
    }

    private void EndGameMode()
    {
        _edgeWatch.Stop();
        _edgeStart = _peekUntil = 0;
        HideLevel();
        if (_hiddenForFullscreen) RevealForGame();
    }

    internal void ToggleFromShortcut()
    {
        if (_hiddenForCapture) return;
        HideLevel();
        if (_hiddenForFullscreen) RevealForGame();
        _peekUntil = Environment.TickCount64 + 750;
        _viewModel.ToggleExpandedCommand.Execute(null);
    }

    internal async Task PlayPointMotion(bool opening)
    {
        var root = IslandScene;
        if (!PointMotion || !IsVisible || _hiddenForCapture || _viewModel.IsExpanded)
        {
            root.RenderTransform = Transform.Identity;
            return;
        }
        var scale = new ScaleTransform();
        root.RenderTransformOrigin = new System.Windows.Point(.5, Math.Clamp((GlassShell.ActualHeight / 2 + 8) / Math.Max(1, root.ActualHeight), 0, 1));
        root.RenderTransform = scale;
        var duration = opening ? 285 : 195;
        void Run(DependencyProperty axis, double point, double mid)
        {
            var motion = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(duration) };
            motion.KeyFrames.Add(new LinearDoubleKeyFrame(opening ? point : 1, KeyTime.FromPercent(0)));
            motion.KeyFrames.Add(new SplineDoubleKeyFrame(mid, KeyTime.FromPercent(opening ? .34 : .66), new KeySpline(.32,0,.2,1)));
            motion.KeyFrames.Add(new SplineDoubleKeyFrame(opening ? 1 : point, KeyTime.FromPercent(1), new KeySpline(.22,.72,.24,1)));
            scale.BeginAnimation(axis, motion);
        }
        Run(ScaleTransform.ScaleXProperty, .012, Math.Clamp(GlassShell.ActualHeight / Math.Max(1,GlassShell.ActualWidth),.05,1));
        Run(ScaleTransform.ScaleYProperty, .06, .87);
        await Task.Delay(duration);
        if ((opening || !_hiddenForFullscreen) && root.RenderTransform == scale) root.RenderTransform = Transform.Identity;
    }

    private void HideLevel()
    {
        _levelUntil = 0;
        GameLevel.Visibility = Visibility.Collapsed;
    }

    private void SyncGameAndTrack(string? property)
    {
        if (property == nameof(IslandViewModel.IsExpanded) && _viewModel.IsExpanded)
        {
            HideLevel();
            if (_hiddenForFullscreen && !_hiddenForCapture) RevealForGame();
        }
        if (property == nameof(IslandViewModel.Audio))
        {
            var audio = _viewModel.Audio;
            var previous = _audioLevel;
            _audioLevel = audio.Availability == AudioAvailability.Available ? (audio.MasterVolumePercent, audio.SystemMuted) : null;
            if (!_edgeWatch.IsEnabled || _hiddenForCapture || _viewModel.IsExpanded || _settingsWindowOpen || _flowOverlayActive ||
                previous is null || _audioLevel is null || previous == _audioLevel) return;
            if (_hiddenForFullscreen) RevealForGame();
            GameLevel.Visibility = Visibility.Visible;
            _levelUntil = Environment.TickCount64 + 1600;
        }
        if (property != nameof(IslandViewModel.Media)) return;
        var old = _track;
        _track = _viewModel.Media.HasSession ? _viewModel.MediaTitle : null;
        if (old == _track || old is null || _track is null || !IsVisible || _viewModel.IsExpanded || !PointMotion) return;
        foreach (var slot in new FrameworkElement[] { CompactArtSlot, CompactMediaSlot })
        {
            var move = new TranslateTransform();
            slot.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(290))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
    }
}
