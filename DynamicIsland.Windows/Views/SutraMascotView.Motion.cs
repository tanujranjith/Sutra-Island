using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Q.Core;

namespace DynamicIsland.Windows.Views;

public partial class SutraMascotView
{
    public static readonly DependencyProperty AccentMotionProperty = DependencyProperty.Register(
        nameof(AccentMotion), typeof(bool), typeof(SutraMascotView), new PropertyMetadata(false, Changed));

    public bool AccentMotion
    {
        get => (bool)GetValue(AccentMotionProperty);
        set => SetValue(AccentMotionProperty, value);
    }

    private QRunState? _accent;
    internal bool AccentActive => _accent != null;

    private void StopAccent()
    {
        if (_accent == null) return;
        _accent = null;
        EchoScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        EchoScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        Echo.BeginAnimation(OpacityProperty, null);
        Aura.BeginAnimation(OpacityProperty, null);
        OrbitRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        Orbit.Opacity = 0;
        AttentionTilt.BeginAnimation(RotateTransform.AngleProperty, null);
        AttentionLift.BeginAnimation(TranslateTransform.YProperty, null);
    }

    private void UpdateAccent()
    {
        if (!AccentMotion) { StopAccent(); return; }
        var next = Speaking ? QRunState.Streaming : State;
        if (_accent == next) return; // Streaming tokens share the same clocks.
        StopAccent();
        _accent = next;
        static DoubleAnimation Loop(double from, double to, int ms) =>
            new(from, to, TimeSpan.FromMilliseconds(ms)) { RepeatBehavior = RepeatBehavior.Forever };
        static DoubleAnimation Settle(double from, int ms) =>
            new(from, 0, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };

        switch (next)
        {
            case QRunState.Listening:
                var ripple = Loop(.91, 1.36, 1450);
                EchoScale.BeginAnimation(ScaleTransform.ScaleXProperty, ripple);
                EchoScale.BeginAnimation(ScaleTransform.ScaleYProperty, ripple);
                Echo.BeginAnimation(OpacityProperty, Loop(.66, 0, 1450));
                AttentionTilt.BeginAnimation(RotateTransform.AngleProperty, Settle(-9, 370));
                break;
            case QRunState.Capturing:
            case QRunState.Thinking:
                Orbit.Opacity = .94;
                OrbitRotation.BeginAnimation(RotateTransform.AngleProperty, Loop(0, 360, 1250));
                break;
            case QRunState.Streaming:
                var breath = Loop(.25, .85, 950);
                breath.AutoReverse = true;
                breath.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
                Aura.BeginAnimation(OpacityProperty, breath);
                break;
            case QRunState.Complete:
                var nod = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                foreach (var (ms, y) in new[] { (0, 0d), (115, 2.4), (260, -1.2), (430, 0d) })
                    nod.KeyFrames.Add(new EasingDoubleKeyFrame(y, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),
                        new SineEase { EasingMode = EasingMode.EaseInOut }));
                AttentionLift.BeginAnimation(TranslateTransform.YProperty, nod);
                Aura.BeginAnimation(OpacityProperty, Settle(.92, 750));
                break;
            default:
                _accent = null;
                break;
        }
    }
}
