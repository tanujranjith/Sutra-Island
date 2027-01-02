using DynamicIsland.Windows.Infrastructure;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class IslandMotionTests
{
    [Fact]
    public void CurvesLandWithoutOvershootOrBackwardMovement()
    {
        foreach (var curve in new Func<double, double>[] { IslandMotion.Reveal, IslandMotion.Expand, IslandMotion.Smooth,
            t => IslandMotion.Dashboard(t, true), t => IslandMotion.Dashboard(t, false) })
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
        for (var frame = 0; frame <= hz; frame++)
            Assert.Equal((double)frame / hz, IslandMotion.Progress(TimeSpan.FromSeconds((double)frame / hz), TimeSpan.FromSeconds(1)), 5);
    }

    [Fact]
    public void MissedFramesDoNotStretchTheTransition()
    {
        var duration = TimeSpan.FromMilliseconds(190);
        Assert.Equal(0, IslandMotion.Progress(TimeSpan.FromMilliseconds(-2), duration));
        Assert.Equal(.8, IslandMotion.Progress(TimeSpan.FromMilliseconds(152), duration));
        Assert.Equal(1, IslandMotion.Progress(TimeSpan.FromMilliseconds(240), duration));
        Assert.Equal(1, IslandMotion.Progress(TimeSpan.Zero, TimeSpan.Zero));
    }

    [Fact]
    public void LabelsCrossFadeWithoutADarkGapOrAJumpOnReversal()
    {
        for (var i = 0; i <= 100; i++)
        {
            var p = i / 100d;
            var outgoing = IslandMotion.ContentOpacity(1, false, p);
            var incoming = IslandMotion.ContentOpacity(0, true, p);
            Assert.InRange(outgoing + incoming, .70, 1.01);
            Assert.Equal(incoming, IslandMotion.ContentOpacity(incoming, false, 0));
            Assert.Equal(outgoing, IslandMotion.ContentOpacity(outgoing, true, 0));
        }
        Assert.Equal(1, IslandMotion.ContentOpacity(0, true, .6));
    }

    [Fact]
    public void UpdateTextAndCheckAppearDuringTheOpening()
    {
        Assert.Equal((0d, 0d, 0d, 0d), IslandMotion.UpdateConfirmation(0, false));
        var middle = IslandMotion.UpdateConfirmation(.5, false);
        Assert.True(middle.Shell > .75 && middle.Opacity == 1 && middle.Content > .85 && middle.Check > 0);
        Assert.Equal((1d, 1d, 1d, 1d), IslandMotion.UpdateConfirmation(1, false));
        Assert.Equal(IslandMotion.UpdateConfirmation(1, false), IslandMotion.UpdateConfirmation(1, true));
        Assert.Equal((0d, 0d, 0d, 1d), IslandMotion.UpdateConfirmation(0, true));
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
