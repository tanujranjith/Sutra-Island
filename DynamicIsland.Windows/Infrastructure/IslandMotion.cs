namespace DynamicIsland.Windows.Infrastructure;

internal static class IslandMotion
{
    // Accelerate early, then let the mask settle without overshooting its bounds.
    public static double Dashboard(double progress, bool opening)
    {
        var t = Math.Clamp(progress, 0, 1);
        var u = 1 - t;
        return opening ? 1 - u * u * u * u * (1 + 3.6 * t)
                       : 1 - u * u * u * (1 + 2.7 * t);
    }

    // Start moving immediately, then distribute the travel across the middle
    // frames before landing at zero velocity, even at the fastest opening speed.
    public static double Expand(double progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return t + t * t * (1 - t);
    }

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

    // Reveal the label as soon as the compact mask has room. The check finishes
    // on the same clock, and stays drawn until the label fades on the way back.
    public static (double Shell, double Opacity, double Content, double Check) UpdateConfirmation(double progress, bool closing) =>
        (closing ? Smooth(progress) : Reveal(progress),
         Smooth(progress / .30),
         closing ? Smooth((progress - .32) / .40) : Smooth((progress - .14) / .44),
         closing ? 1d : Smooth((progress - .28) / .72));

    public static double ContentOpacity(double from, bool entering, double progress)
    {
        var amount = entering ? Smooth((progress - .1) / .5) : Smooth(progress / .5);
        return from + ((entering ? 1d : 0d) - from) * amount;
    }
}
