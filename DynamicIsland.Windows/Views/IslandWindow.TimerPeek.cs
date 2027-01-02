using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using Point = System.Windows.Point;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private Guid? _peekId;
    private bool _peekOpening;
    private readonly RectangleGeometry _peekClip = new();
    private readonly MatrixTransform _hitMotion = new();
    private readonly TranslateTransform _surfaceMotion = new();
    internal double PeekProgress => (double)GetValue(PeekClockProperty) / (JoinTime + GrowTime);
    private readonly RectangleGeometry _serviceClip = new();
    private readonly MatrixTransform _dialMotion = new();
    private readonly TranslateTransform _badgeMotion = new();
    private readonly TranslateTransform _controlsMotion = new();
    private static readonly DependencyProperty PeekClockProperty = DependencyProperty.Register(
        "PeekClock", typeof(double), typeof(IslandWindow), new PropertyMetadata(0d,
            (owner, args) => ((IslandWindow)owner).PaintTimerPeek((double)args.NewValue)));

    private void BeginTimerPeek()
    {
        if (_orbit != null || !_viewModel.ShowTimerOrb || _viewModel.HasUrgentAlert || _timerPanelOpen ||
            WorkspaceMenuOpen || _flowOverlayActive || _viewModel.ShowBanner ||
            _viewModel.DisplayTimer is not { } timer) return;
        _peekId ??= timer.Id;
        RefreshActivityLayout();
        _idleTimer.Stop();
        _collapseTimer.Stop();
        SetDimmed(false);
        SyncUpdateProgressCard();
        CompactTimerOrb.Opacity = 0;
        TimerPeek.Visibility = Visibility.Visible;
        RefreshTimerPeek();
        PaintTimerPeek((double)GetValue(PeekClockProperty));
        MoveTimerPeek(true);
    }

    private void MoveTimerPeek(bool open)
    {
        if ((_peekId == null && _orbit == null) || _peekOpening == open) return;
        _peekOpening = open;
        var from = (double)GetValue(PeekClockProperty);
        var to = open ? JoinTime + GrowTime : 0;
        if (_viewModel.IsReducedMotion || Math.Abs(from - to) < .1)
        {
            BeginAnimation(PeekClockProperty, null);
            if (open) { SetValue(PeekClockProperty, to); FinishJoin(); }
            else HideTimerPeek();
            return;
        }
        // One reversible clock keeps the join and expansion sequential even on a quick exit.
        var motion = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(Math.Abs(from - to) * (open ? 1 : .65)));
        Timeline.SetDesiredFrameRate(motion, 60);
        motion.Completed += (_, _) =>
        {
            if (_peekOpening != open) return;
            if (!open) HideTimerPeek();
            else if (!FinishJoin() && !TimerPeek.IsMouseOver && !CompactTimerOrb.IsMouseOver) _leaveDelay.Start();
        };
        BeginAnimation(PeekClockProperty, motion);
    }

    private void HideTimerPeek()
    {
        if (_orbit != null) { EndActivity(); return; }
        if (_peekId == null) return;
        _peekId = null;
        CompactStatusLane.Opacity=StatsStatusLane.Opacity=1;
        _peekOpening = false;
        BeginAnimation(PeekClockProperty, null);
        SetValue(PeekClockProperty, 0d);
        TimerPeek.Visibility = Visibility.Collapsed;
        CompactTimerOrb.Opacity = 1;
        RefreshActivityLayout();
        SyncUpdateProgressCard();
    }

    private void TimerPeek_Enter(object sender, System.Windows.Input.MouseEventArgs e) => MoveTimerPeek(true);
    private void TimerPeek_Leave(object sender, System.Windows.Input.MouseEventArgs e) {
        if (_latched) return;
        if (_viewModel.IsReducedMotion) MoveTimerPeek(false);
        else _leaveDelay.Start();
    }

    private void RefreshTimerPeek()
    {
        if (_peekId is not { } id) return;
        if (!_viewModel.ShowTimerOrb || _viewModel.HasUrgentAlert || _viewModel.ShowBanner ||
            _viewModel.ActiveTimer(id) is not { } timer)
        {
            HideTimerPeek();
            return;
        }
        var paused = timer.Phase == TimerPhase.Paused;
        PeekLabel.Text = string.IsNullOrWhiteSpace(timer.Label) ? "Countdown" : timer.Label;
        PeekLabel.ToolTip = PeekLabel.Text;
        PeekPause.Content = paused ? "\uE768" : "\uE769";
        AutomationProperties.SetName(PeekPause, paused ? "Resume timer" : "Pause timer");
        PeekCaption.Text = paused ? "paused" : "remaining";
        var time = _viewModel.TimerRemainingFor(timer);
        PeekDigits.Text = TimerAlarmService.FormatDuration(time);
        var fraction = Math.Clamp(time.TotalSeconds / Math.Max(1, timer.TotalSeconds), 0, 1);
        PeekArc.StrokeDashArray = new DoubleCollection { Math.PI * (126 - 8) * fraction / 4, 200 };
    }

    private void PaintTimerPeek(double ms)
    {
        if (_peekId == null && _orbit == null) return;
        static double Ease(double x)
        {
            x = Math.Clamp(x, 0, 1);
            return x * x * (3 - 2 * x);
        }
        static void Place(FrameworkElement element, double x, double y, double w, double h)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            element.Width = w;
            element.Height = h;
        }

        var join = Ease(ms / JoinTime);
        var expand = Infrastructure.IslandMotion.Dashboard((ms - JoinTime) / GrowTime, true);
        var center = ActualWidth / 2;
        var radius = CompactTimerOrb.Width / 2;
        var cy = CompactTimerOrb.Margin.Top + radius;
        var initial = center + (_orbit == null ? TimerOrbTranslate.X : _originX);
        var edge = center + GlassShell.VisibleSize.Width / 2;
        var orb = initial + (edge + radius - 3 - initial) * join;
        var start = center - GlassShell.VisibleSize.Width / 2;
        var width = _orbit == null ? Math.Max(360, initial + radius - start) : Math.Min(ActualWidth - 12, ActivityWidth);
        var left = start + (center - width / 2 - start) * expand;
        var right = orb + radius + (center + width / 2 - orb - radius) * expand;
        var height = Math.Max(cy - 8, radius) * 2;
        height += ((_orbit == null ? 160 : _activityHeight) - height) * expand;
        var top = cy - Math.Max(cy - 8, radius);
        // Resize only the render mask. Changing Width/Height and Canvas.Left
        // here used to measure the entire overlay on every animation tick.
        var hitLeft = Math.Min(left, initial - radius);
        PeekHit.Width = PeekHit.Height = 1;
        PeekHit.RenderTransform = _hitMotion;
        _hitMotion.Matrix = new Matrix(Math.Max(initial + radius, right) - hitLeft, 0, 0, height, hitLeft, top);
        PeekSurface.Width = Math.Max(width, initial + radius - start);
        PeekSurface.Height = _orbit == null ? 160 : _activityHeight;
        PeekSurface.RenderTransform = _surfaceMotion;
        _surfaceMotion.X = left;
        _surfaceMotion.Y = top;
        _peekClip.Rect = new Rect(0, 0, right-left, height);
        _peekClip.RadiusX = _peekClip.RadiusY = Math.Min(32, height / 2);
        PeekSurface.Clip = _peekClip;
        PeekSurface.Opacity = Ease(expand / .32);

        // Tangent curves fill the gap between the two round edges before the card grows.
        var neck = Ease((join - .08) / .92);
        CompactStatusLane.Opacity = StatsStatusLane.Opacity = 1 - Ease(join/.28);
        PeekBridge.Visibility = neck > 0 && expand < .32 ? Visibility.Visible : Visibility.Collapsed;
        if (PeekBridge.Visibility == Visibility.Visible)
        {
            var x = edge - radius;
            var mid = (x + orb) / 2;
            var half = radius * Math.Sqrt(neck);
            var path = new StreamGeometry();
            using (var p = path.Open())
            {
                p.BeginFigure(new Point(x, cy - radius), true, true);
                p.BezierTo(new(mid, cy - radius), new(x + radius * .55, cy - half), new(mid, cy - half), true, true);
                p.BezierTo(new(orb - radius * .55, cy - half), new(mid, cy - radius), new(orb, cy - radius), true, true);
                p.LineTo(new(orb, cy + radius), true, true);
                p.BezierTo(new(mid, cy + radius), new(orb - radius * .55, cy + half), new(mid, cy + half), true, true);
                p.BezierTo(new(x + radius * .55, cy + half), new(mid, cy + radius), new(x, cy + radius), true, true);
            }
            path.Freeze();
            PeekBridge.Data = path;
        }

        if (_orbit != null)
        {
            if(JoinedService.Child!=null)
            {
                Place(JoinedService,center-width/2,top,width,_activityHeight);
                _serviceClip.Rect = new Rect(left-center+width/2,0,right-left,height);
                _serviceClip.RadiusX = _serviceClip.RadiusY = Math.Min(32,height/2);
                JoinedService.Clip = expand>=1 ? null : _serviceClip;
                JoinedService.Opacity=_orbit==TrayOrb ? Ease((expand-.36)/.50) : Ease((expand-.52)/.48);
                JoinedService.IsHitTestVisible=expand>.9;
            }
            OrbitBadge.Width = OrbitBadge.Height = 2 * radius;
            OrbitBadge.RenderTransform = _badgeMotion;
            _badgeMotion.X = orb - radius;
            _badgeMotion.Y = cy - radius;
            OrbitBadge.Opacity = 1 - Ease(expand/.82);
            ActivityBody.Width = Math.Max(1,width-44);
            Canvas.SetLeft(ActivityBody,center-width/2+22);
            Canvas.SetTop(ActivityBody,top+17);
            ActivityBody.Opacity = Ease((expand-.48)/.52);
            ActivityBody.IsHitTestVisible = expand>.9;
            return;
        }

        var size = 2 * radius + (126 - 2 * radius) * expand;
        var dialX = orb + (right - 81 - orb) * expand;
        // Measure the text and ring once at their final size. Moving the dial
        // should not reflow text or rebuild the stroke collection on every frame.
        PeekDial.Width = PeekDial.Height = 126;
        PeekDial.RenderTransform = _dialMotion;
        _dialMotion.Matrix = new Matrix(size/126, 0, 0, size/126,
            dialX - size/2, cy + (top + 80 - cy) * expand - size/2);
        var reveal = Ease((expand - .46) / .54);
        PeekIcon.Opacity = 1 - reveal;
        PeekTime.Opacity = PeekControls.Opacity = reveal;
        PeekControls.IsHitTestVisible = reveal > .9;
        PeekControls.RenderTransform = _controlsMotion;
        _controlsMotion.X = left + 20;
        _controlsMotion.Y = top + 25;
    }

    private void PeekPause_Click(object sender, RoutedEventArgs e)
    {
        if (_peekId is { } id) _viewModel.ToggleTimer(id);
        RefreshTimerPeek();
    }

    private void PeekMinute_Click(object sender, RoutedEventArgs e)
    {
        if (_peekId is { } id) _viewModel.ExtendTimer(id);
        RefreshTimerPeek();
    }

    private void PeekCancel_Click(object sender, RoutedEventArgs e)
    {
        if (_peekId is not { } id) return;
        HideTimerPeek();
        _viewModel.CancelTimer(id);
    }
}
