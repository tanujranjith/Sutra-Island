using DynamicIsland.Windows.Services.Flow;
using Xunit;
using static DynamicIsland.Windows.Services.Flow.FlowKeyGate;

namespace DynamicIsland.Windows.Tests;

public class FlowGestureTests
{
    private readonly FlowKeyGate gate = new(() => true) { DoubleTap = true };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoCleanTapsToggleOnSecondRelease(bool handsFree)
    {
        var press = handsFree ? Signal.None : Signal.Pressed;
        Assert.Equal(press, gate.OnKey(VkRightCtrl, true, 100, handsFree).Signal);
        Assert.Equal(handsFree ? Signal.None : Signal.Released, gate.OnKey(VkRightCtrl, false, 180, handsFree).Signal);
        Assert.Equal(press, gate.OnKey(VkRightCtrl, true, 310, handsFree).Signal);
        Assert.Equal(Signal.Toggle, gate.OnKey(VkRightCtrl, false, 415, handsFree).Signal);
        Assert.False(gate.Held);
    }

    [Fact]
    public void TapThenHoldIsOrdinaryDictation()
    {
        gate.OnKey(VkRightCtrl, true, 100);
        gate.OnKey(VkRightCtrl, false, 180);
        gate.OnKey(VkRightCtrl, true, 310);
        Assert.Equal(Signal.Released, gate.OnKey(VkRightCtrl, false, 920).Signal);
    }

    [Fact]
    public void OrdinaryCtrlSpaceAndTypingBreakTheTapSequence()
    {
        gate.OnKey(VkRightCtrl, true, 100);
        Assert.Equal(new Decision(Signal.Cancelled, false), gate.OnKey(32, true, 180));
        gate.OnKey(VkRightCtrl, false, 195);
        gate.OnKey(32, false, 220);
        gate.OnKey(VkRightCtrl, true, 260);
        Assert.Equal(Signal.Released, gate.OnKey(VkRightCtrl, false, 320).Signal);
        gate.OnKey(65, true, 330);
        gate.OnKey(VkRightCtrl, true, 380);
        Assert.Equal(Signal.Released, gate.OnKey(VkRightCtrl, false, 420).Signal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeliberateSpaceSwitchesModeOnceAndConsumesBothEdges(bool locked)
    {
        gate.LockKeys = locked;
        gate.OnKey(VkRightCtrl, true, 100);
        Assert.Equal(new Decision(Signal.Writing, true), gate.OnKey(32, true, 480));
        Assert.Equal(new Decision(Signal.None, true), gate.OnKey(32, true, 520));
        Assert.Equal(Signal.Released, gate.OnKey(VkRightCtrl, false, 830).Signal);
        Assert.Equal(new Decision(Signal.None, true), gate.OnKey(32, false, 840));
    }

    [Fact]
    public void HandsFreeLeavesTypingAlone()
    {
        gate.OnKey(VkRightCtrl,true,10,true);
        Assert.False(gate.OnKey(67,true,500,true).Swallow);
        Assert.Equal(Signal.None,gate.OnKey(VkRightCtrl,false,550,true).Signal);
    }
}
