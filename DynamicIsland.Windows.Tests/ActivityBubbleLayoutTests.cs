using DynamicIsland.Windows.Infrastructure;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class ActivityBubbleLayoutTests
{
    [Theory]
    [InlineData(38)]
    [InlineData(54)]
    [InlineData(62)]
    public void HoverOpensStraightRowWithoutMovingFirstTarget(double size)
    {
        var closed = ActivityBubbleLayout.Measure(150, size, 3, true, false, 500);
        var open = ActivityBubbleLayout.Measure(150, size, 3, true, true, 500);
        Assert.True(closed.Stride > 0 && closed.Stride < size);
        Assert.Equal(closed.Center(0), open.Center(0));
        Assert.Equal(3 * size + 20, open.Span);
        Assert.Equal(open, ActivityBubbleLayout.Measure(150, size, 3, false, false, 500));
        Assert.Equal(open, ActivityBubbleLayout.Measure(150, size, 3, false, true, 500));
    }

    [Fact]
    public void LimitedSpaceKeepsLastBubbleInsideWindow()
    {
        var row = ActivityBubbleLayout.Measure(160, 60, 3, false, false, 300);
        Assert.Equal(270, row.Center(2));
        Assert.Equal(0, ActivityBubbleLayout.Measure(160, 60, 0, true, false, 300).Span);
        Assert.Equal(60, ActivityBubbleLayout.Measure(160, 60, 1, true, false, 300).Span);
    }
}
