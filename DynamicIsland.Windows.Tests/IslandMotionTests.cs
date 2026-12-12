using DynamicIsland.Windows.Infrastructure;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class IslandMotionTests
{
    [Fact]
    public void CurvesLandWithoutOvershootOrBackwardMovement()
    {
        foreach (var curve in new Func<double, double>[] { IslandMotion.Reveal, IslandMotion.Smooth })
        {
            Assert.Equal(0, curve(-1));
            Assert.Equal(1, curve(2));
            for (var i = 1; i <= 100; i++)
                Assert.InRange(curve(i / 100d), curve((i - 1) / 100d), 1);
            Assert.True(1 - curve(.99) < .001);
        }
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(144)]
    public void AnimationClockTracksDisplayCadence(int hz)
    {
        Assert.Equal(1000, IslandMotion.FrameStep(1000d / hz) * hz, 5);
        Assert.InRange(IslandMotion.FrameStep(300), 33, 34);
    }

    [Fact]
    public void ReversingPartwayThroughDockingUsesLessTime()
    {
        Assert.Equal(320, IslandMotion.DockDuration(1).TotalMilliseconds);
        Assert.Equal(160, IslandMotion.DockDuration(.25).TotalMilliseconds);
        Assert.Equal(144, IslandMotion.DockDuration(0).TotalMilliseconds);
    }

    [Fact]
    public void ReversalsShortenOnlyTheRemainingTravel()
    {
        var full = TimeSpan.FromMilliseconds(200);
        Assert.Equal(full, IslandMotion.Retarget(full, 600, 600));
        Assert.Equal(100, IslandMotion.Retarget(full, 150, 600).TotalMilliseconds);
        Assert.Equal(90, IslandMotion.Retarget(full, 1, 600).TotalMilliseconds);
    }
}
