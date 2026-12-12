namespace DynamicIsland.Windows.Infrastructure;

internal static class IslandMotion
{
    // A responsive start and a long, flat landing. No overshoot of the window bounds.
    public static double Reveal(double progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        var remaining = 1 - t;
        return 1 - remaining * remaining * (1 - .2 * t);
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

    // Sample elapsed time from the start of this transition. A busy frame must not
    // leave a backlog of animation time to play out after the UI thread recovers.
    public static double Progress(TimeSpan elapsed, TimeSpan duration) =>
        duration <= TimeSpan.Zero ? 1 : Math.Clamp((double)elapsed.Ticks / duration.Ticks, 0, 1);

    public static double ContentOpacity(double from, bool entering, double progress)
    {
        var amount = entering ? Smooth((progress - .1) / .5) : Smooth(progress / .5);
        return from + ((entering ? 1d : 0d) - from) * amount;
    }
}
