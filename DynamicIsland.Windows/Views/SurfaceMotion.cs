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
        if (intensity == AnimationIntensity.Reduced || !element.IsLoaded)
        {
            Settle(element);
            return;
        }

        var shift = element.RenderTransform as TranslateTransform;
        if (shift is null || shift.IsFrozen) element.RenderTransform = shift = new TranslateTransform();
        var expressive = intensity == AnimationIntensity.Expressive;
        var distance = expressive ? 1.25 : 1;
        var duration = TimeSpan.FromMilliseconds(expressive ? 185 : 145);
        DoubleAnimation Transition(double from, double to) => new(from, to, duration)
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = IslandWindow.IslandMorphEase(true)
        };
        shift.BeginAnimation(TranslateTransform.XProperty, x == 0 ? null : Transition(x * distance, 0));
        shift.BeginAnimation(TranslateTransform.YProperty, y == 0 ? null : Transition(y * distance, 0));
        element.BeginAnimation(UIElement.OpacityProperty, Transition(.68, 1));
    }
}
