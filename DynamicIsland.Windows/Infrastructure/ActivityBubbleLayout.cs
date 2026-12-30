namespace DynamicIsland.Windows.Infrastructure;

/// <summary>All distances are horizontal, in DIPs relative to the Island center.</summary>
internal readonly record struct ActivityBubbleLayout(double First, double Stride, double Size, int Count)
{
    internal double Center(int index) => First + Stride * index;
    internal double Span => Count == 0 ? 0 : Size + (Count - 1) * Stride;

    internal static ActivityBubbleLayout Measure(double first, double size, int count,
        bool stacked, bool hovered, double availableRight)
    {
        var gap = stacked && !hovered ? size * .42 : size + 10;
        var room = Math.Max(0, availableRight - first - size / 2);
        var stride = count > 1 ? Math.Min(gap, room / (count - 1)) : 0;
        return new(first, stride, size, count);
    }
}
