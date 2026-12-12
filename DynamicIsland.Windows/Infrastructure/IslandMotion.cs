namespace DynamicIsland.Windows.Infrastructure;

internal static class IslandMotion
{
    // A responsive start and a long, flat landing. No overshoot of the window bounds.
    public static double Reveal(double progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        var remaining = 1 - t;
        return 1 - remaining * remaining * remaining * (1 + 2 * t);
    }

    public static double Smooth(double progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static TimeSpan Retarget(TimeSpan fullDuration, double remaining, double fullDistance)
    {
        if (fullDistance <= 0) return fullDuration;
        return fullDuration * Math.Clamp(Math.Sqrt(Math.Max(0, remaining) / fullDistance), .45, 1);
    }

    // Native window placement and the WPF mask share a clock duration and easing.
    public static TimeSpan DockDuration(double remaining) =>
        Retarget(TimeSpan.FromMilliseconds(320), remaining, 1);

    // Respect 30/60/120 Hz render intervals. Bound the jump after a stalled UI thread.
    public static double FrameStep(double deltaMs) => Math.Clamp(deltaMs, 0, 1000d / 30);
}
