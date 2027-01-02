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
    // Headless Windows runners disable client animations. The isolated visual test
    // exercises the enabled path without changing any system preferences.
    internal bool VerifyClientAnimations { get; set; }
    private bool PointMotion => !_viewModel.IsReducedMotion && (SystemParameters.ClientAreaAnimation || VerifyClientAnimations);

    private bool ClockOnly => _viewModel.Settings.PinnedGlance==IslandGlance.None && !_viewModel.IsStatsStyle && _viewModel.ShowCompactMediaContent && _viewModel.ShowClock && !_viewModel.Media.HasSession &&
        !_viewModel.ShowPrivacyInUse && !_viewModel.ShowCompactRam && !_viewModel.CompactVoiceVisible && !_viewModel.ShowBanner &&
        !_viewModel.ShowTimerOrb && !_timerViewModel.IsStopwatchRunning && !_flowOverlayActive;

    private readonly DispatcherTimer _levelTimer = new(DispatcherPriority.Background)
        { Interval = TimeSpan.FromMilliseconds(1550) };
    private void CompactWave_Click(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_viewModel.ShowVolume) CompactMixer_Click(sender,e);
    }
    private void CompactMixer_Click(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        var wasShowingLevel = GameLevel.IsVisible;
        HideLevel();
        if (wasShowingLevel) ApplyLayout(true);
        if (_viewModel.ShowQSurface || _viewModel.IsExpanded || _flowOverlayActive) return;
        CompactAudio.Margin = new Thickness(0, Metrics().cH + 6, 0, 0);
        CompactAudio.Background = _viewModel.AlbumBackdropEnabled
            ? new System.Windows.Media.ImageBrush(_viewModel.AlbumWash) { Stretch = System.Windows.Media.Stretch.Fill }
            : _viewModel.IslandSurfaceBrush;
        GraphiteDeck.OpenCompactAudio(CompactAudio);
    }
    private bool _levelLeaving;
    private int _levelRevision;

    private void SetLevelFace(bool show, bool animate)
    {
        CompactForeground.IsHitTestVisible = !show;
        CompactForeground.Visibility = show && !animate ? Visibility.Hidden : Visibility.Visible;
        GameLevel.IsHitTestVisible = show;
        void Fade(UIElement face, bool entering, int delay, int length)
        {
            var from = face.Opacity;
            face.BeginAnimation(OpacityProperty, null);
            face.Opacity = entering ? 1 : 0;
            if (!animate) return;
            var motion = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            motion.KeyFrames.Add(new LinearDoubleKeyFrame(from, TimeSpan.Zero));
            if (delay > 0) motion.KeyFrames.Add(new LinearDoubleKeyFrame(from, TimeSpan.FromMilliseconds(delay)));
            motion.KeyFrames.Add(new SplineDoubleKeyFrame(face.Opacity, TimeSpan.FromMilliseconds(delay + length),
                new KeySpline(.22, .65, .28, 1)));
            if (face == CompactForeground && !entering)
                motion.Completed += (_, _) => { if (!face.IsHitTestVisible && face.Opacity == 0) face.Visibility = Visibility.Hidden; };
            face.BeginAnimation(OpacityProperty, motion);
        }
        Fade(CompactForeground, !show, show ? 0 : 45, show ? 85 : 145);
        Fade(GameLevel, show, show ? 65 : 0, show ? 155 : 90);
    }

    private void ShowDesktopLevel()
    {
        if (GameLevel.Visibility != Visibility.Visible || _levelLeaving)
        {
            ++_levelRevision;
            _levelLeaving = false;
            if (!GameLevel.IsVisible)
            {
                CompactForeground.Width = Math.Max(1, CompactForeground.ActualWidth);
                CompactForeground.Height = Math.Max(1, CompactForeground.ActualHeight);
                GameLevel.Opacity = 0;
            }
            GameLevel.Visibility = Visibility.Visible;
            SetLevelFace(true, PointMotion);
            ApplyLayout(PointMotion);
        }
        // A held volume key extends one deadline. Do not restart the shell
        // animation or enqueue a separate delayed continuation for each tick.
        _levelUntil = Environment.TickCount64 + 1550;
        _levelTimer.Stop();
        _levelTimer.Tick -= LevelElapsed;
        _levelTimer.Tick += LevelElapsed;
        _levelTimer.Interval = TimeSpan.FromMilliseconds(1550);
        _levelTimer.Start();
    }
    private void LevelElapsed(object? sender, EventArgs e)
    {
        if (GameLevel.IsMouseOver || GameLevel.IsMouseCaptureWithin)
        {
            _levelTimer.Interval = TimeSpan.FromMilliseconds(160);
            return;
        }
        _levelTimer.Stop();
        if (!PointMotion || _viewModel.IsExpanded) { HideLevel(); ApplyLayout(false); return; }
        _levelLeaving = true;
        var revision = ++_levelRevision;
        SetLevelFace(false, true);
        ApplyLayout(true);
        var finish = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(215) };
        finish.Tick += (_, _) =>
        {
            finish.Stop();
            if (revision == _levelRevision) HideLevel();
        };
        finish.Start();
    }

    private void LevelInput(object sender,RoutedPropertyChangedEventArgs<double> args)
    {
        if (sender is System.Windows.Controls.Slider { IsMouseCaptureWithin:true })
            _viewModel.MasterLevel((int)Math.Round(args.NewValue));
    }
    private void GameVolumeChanged(object sender,RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Slider slider)
            _viewModel.MasterLevel((int)Math.Round(slider.Value));
        _levelUntil=Environment.TickCount64+1600;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ForegroundInput
    {
        public uint Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread,ref ForegroundInput state);

    private static bool CanRevealAtEdge()
    {
        var state=new ForegroundInput { Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf<ForegroundInput>() };
        return GetGUIThreadInfo(0,ref state) && state.Capture==IntPtr.Zero && state.MoveSize==IntPtr.Zero &&
            state.MenuOwner==IntPtr.Zero && Forms.Control.MouseButtons==Forms.MouseButtons.None && Forms.Cursor.Current!=null;
    }

    private void WatchFullscreenEdge()
    {
        if (_hiddenForCapture || _flowOverlayActive || _settingsWindowOpen || !_sourceReady) return;
        var now = Environment.TickCount64;
        if (GameLevel.IsMouseCaptureWithin || GameLevel.IsMouseOver) _levelUntil=now+900;
        if (_levelUntil != 0 && now >= _levelUntil) HideLevel();
        var screen = Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).Bounds;
        var pt = Forms.Cursor.Position;
        var clip = Forms.Cursor.Clip;
        var atEdge = clip.Contains(screen) && pt.Y >= screen.Top && pt.Y < screen.Top + 4
            && Math.Abs(pt.X - screen.Left - screen.Width / 2) < 76 && CanRevealAtEdge();
        if (!atEdge) _edgeStart = 0;
        else if (_edgeStart == 0) _edgeStart = now;
        else if (now - _edgeStart >= 300)
        {
            if (_hiddenForFullscreen) RevealForGame();
            _peekUntil = now + 1050;
        }
        if (_viewModel.IsExpanded && !_viewModel.PinExpanded && !_viewModel.InteractionProtected &&
            !_viewModel.ShowQSurface && !GlassShell.IsMouseOver && !_timerPanelOpen && !_hiddenForFullscreen &&
            now>=Math.Max(_peekUntil,_levelUntil))
        {
            _viewModel.IsExpanded=false;
            _peekUntil=now+320;
        }
        if (CompactAudio.IsVisible || _hiddenForFullscreen || _viewModel.IsExpanded || _timerPanelOpen || _viewModel.InteractionProtected) return;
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
        if (!PointMotion || !IsVisible || _hiddenForCapture || (opening && _viewModel.IsExpanded))
        {
            root.RenderTransform = Transform.Identity;
            return;
        }
        var scale = new ScaleTransform();
        root.RenderTransformOrigin = new System.Windows.Point(.5, Math.Clamp((GlassShell.ActualHeight / 2 + 8) / Math.Max(1, root.ActualHeight), 0, 1));
        root.RenderTransform = scale;
        var duration = opening ? 340 : 235;
        var mark=LaunchMark;
        mark.Visibility=Visibility.Visible;
        var counter=new ScaleTransform();
        mark.RenderTransformOrigin=new System.Windows.Point(.5,.5);
        mark.RenderTransform=counter;
        var inverse=Math.Max(1,GlassShell.ActualWidth/Math.Max(1,GlassShell.ActualHeight));
        var ratio=new DoubleAnimationUsingKeyFrames();
        ratio.KeyFrames.Add(new LinearDoubleKeyFrame(opening?inverse:1,KeyTime.FromPercent(0)));
        ratio.KeyFrames.Add(new LinearDoubleKeyFrame(opening?inverse:1,KeyTime.FromPercent(opening?.34:.4)));
        ratio.KeyFrames.Add(new LinearDoubleKeyFrame(opening?1:inverse,KeyTime.FromPercent(opening?.6:.66)));
        ratio.KeyFrames.Add(new LinearDoubleKeyFrame(opening?1:inverse,KeyTime.FromPercent(1)));
        ratio.Duration=TimeSpan.FromMilliseconds(duration);
        counter.BeginAnimation(ScaleTransform.ScaleXProperty,ratio);
        var fade=new DoubleAnimationUsingKeyFrames { Duration=TimeSpan.FromMilliseconds(duration) };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(opening?1:0,KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(opening?1:0,KeyTime.FromPercent(opening?.40:.41)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(opening?0:1,KeyTime.FromPercent(.61)));
        mark.BeginAnimation(OpacityProperty,fade);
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
        if (root.RenderTransform==scale) mark.Visibility=Visibility.Collapsed;
        if ((opening || !_hiddenForFullscreen) && root.RenderTransform == scale) root.RenderTransform = Transform.Identity;
    }

    private void HideLevel()
    {
        ++_levelRevision;
        _levelLeaving = false;
        CompactForeground.Width = CompactForeground.Height = double.NaN;
        SetLevelFace(false, false);
        _levelTimer.Stop();
        _levelTimer.Tick -= LevelElapsed;
        _levelUntil = 0;
        GameLevel.Visibility = Visibility.Collapsed;
    }

    private void SyncGameAndTrack(string? property)
    {
        if (property == nameof(IslandViewModel.IsExpanded) && _viewModel.IsExpanded)
        {
            HideLevel();
            if (CompactAudio.IsVisible) GraphiteDeck.CloseDrawer();
            if (_hiddenForFullscreen && !_hiddenForCapture) RevealForGame();
        }
        if (property == nameof(IslandViewModel.Audio))
        {
            var audio = _viewModel.Audio;
            var previous = _audioLevel;
            _audioLevel = audio.Availability == AudioAvailability.Available ? (audio.MasterVolumePercent, audio.SystemMuted) : null;
            if (_hiddenForCapture || CompactAudio.IsVisible || _viewModel.IsExpanded || _settingsWindowOpen || _flowOverlayActive || MarkupHost.Child!=null ||
                WorkspaceMenuOpen || _timerPanelOpen || _viewModel.CompactVoiceVisible || _peekId!=null || _orbit!=null ||
                !_viewModel.ShowVolume || _viewModel.HasUrgentAlert ||
                previous is null || _audioLevel is null || previous == _audioLevel) return;
            if (!_edgeWatch.IsEnabled) { ShowDesktopLevel();return; }
            if (_hiddenForFullscreen) RevealForGame();
            if (GameLevel.Visibility != Visibility.Visible)
            {
                GameLevel.Visibility = Visibility.Visible;
                SetLevelFace(true, false);
                ApplyLayout(true);
            }
            _levelUntil = Environment.TickCount64 + 1600;
        }
        if (property != nameof(IslandViewModel.Media)) return;
        var old = _track;
        var media = _viewModel.Media;
        _track = media.HasSession ? $"{media.SourceAppId}\n{media.SourceAppName}\n{media.Title}\n{media.Artist}\n{media.Album}" : null;
        if (old==_track)
        {
            if (!ReferenceEquals(_lastCover,media.Artwork) && PointMotion)
                Dispatcher.BeginInvoke(CacheTrack,DispatcherPriority.ContextIdle);
            _lastCover=media.Artwork;
            return;
        }
        _lastCover=media.Artwork;
        if ((old==null || _track==null) && IsLoaded && !_viewModel.IsExpanded) ApplyLayout(animate:true);
        if (old!=null && _track!=null && IsVisible && !_viewModel.IsExpanded && PointMotion && _previousMedia!=null)
        {
            PreviousTrack.Source=_previousMedia;
            PreviousTrack.Visibility=Visibility.Visible;
            var rev=++_trackRevision;
            var distance=NowTrack.ActualWidth+14;
            Slide(PreviousTrack,0,-distance);
            Slide(NowTrack,distance,0);
            _=ClearSlide(rev);
        }
        if (_track!=null && PointMotion)
            Dispatcher.BeginInvoke(CacheTrack,DispatcherPriority.ContextIdle);
    }

    private byte[]? _lastCover;
    private int _trackRevision;
    private System.Windows.Media.Imaging.RenderTargetBitmap? _previousMedia;
    private void CacheTrack()
    {
        var w=(int)Math.Ceiling(NowTrack.ActualWidth);
        var h=(int)Math.Ceiling(NowTrack.ActualHeight);
        if (!NowTrack.IsVisible || w<=0 || h<=0 || _viewModel.IsExpanded) return;
        var image=new System.Windows.Media.Imaging.RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()) dc.DrawRectangle(new VisualBrush(NowTrack),null,new Rect(0,0,w,h));
        image.Render(visual);
        image.Freeze();
        _previousMedia=image;
    }

    private static void Slide(UIElement slot,double from,double to)
    {
        var move=new TranslateTransform();
        slot.RenderTransform=move;
        move.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(310))
            {EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut}});
    }

    private async Task ClearSlide(int revision)
    {
        await Task.Delay(325);
        if (revision!=_trackRevision) return;
        PreviousTrack.Visibility=Visibility.Collapsed;
        PreviousTrack.Source=null;
        NowTrack.RenderTransform=Transform.Identity;
        CacheTrack();
    }
}
