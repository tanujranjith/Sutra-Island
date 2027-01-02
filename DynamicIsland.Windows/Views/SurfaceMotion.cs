using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Views;

internal static class SurfaceMotion
{
    public static void Settle(FrameworkElement element)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        if (element.RenderTransform is not TranslateTransform { IsFrozen: false } shift) return;
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        shift.BeginAnimation(TranslateTransform.YProperty, null);
    }

    // Animate presentation only. The layout and focus target are final from the first frame.
    public static void Enter(FrameworkElement element, AnimationIntensity intensity, double x = 0, double y = 4)
    {
        if (intensity == AnimationIntensity.Reduced || !SystemParameters.ClientAreaAnimation || !element.IsLoaded || !element.IsVisible)
        {
            Settle(element);
            return;
        }

        var shift = element.RenderTransform as TranslateTransform;
        if (shift is null || shift.IsFrozen) element.RenderTransform = shift = new TranslateTransform();
        var expressive = intensity == AnimationIntensity.Expressive;
        var distance = expressive ? 1.15 : 1;
        var duration = TimeSpan.FromMilliseconds(expressive ? 255 : 205);
        DoubleAnimation Transition(double from, double to) => new(from, to, duration)
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = IslandWindow.IslandMorphEase(true)
        };
        var moving = shift.HasAnimatedProperties && element.Opacity < .995;
        var dx = moving ? shift.X : x * distance;
        var dy = moving ? shift.Y : y * distance;
        var alpha = moving ? element.Opacity : .32;
        shift.BeginAnimation(TranslateTransform.XProperty, dx == 0 ? null : Transition(dx, 0));
        shift.BeginAnimation(TranslateTransform.YProperty, dy == 0 ? null : Transition(dy, 0));
        element.BeginAnimation(UIElement.OpacityProperty, Transition(alpha, 1));
    }
}
