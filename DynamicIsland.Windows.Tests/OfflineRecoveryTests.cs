using DynamicIsland.Windows.Models;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class OfflineRecoveryTests
{
    [Fact]
    public void StartupAndDuplicateEventsDoNotTriggerOrExtendSuccess()
    {
        var state = new OfflineRecovery();
        state.Observe(true, 0);
        Assert.Equal(ConnectionPhase.Online, state.Phase);
        state.Observe(false, 10);
        Assert.Equal(10, state.SecondsLeft(10));
        Assert.Equal(1, state.SecondsLeft(10009));
        Assert.Equal(0, state.SecondsLeft(10010));
        state.Observe(true, 10010);
        state.Observe(true, 12509);
        Assert.Equal(ConnectionPhase.Restored, state.Phase);
        state.Observe(true, 12510);
        Assert.Equal(ConnectionPhase.Online, state.Phase);
    }

    [Fact]
    public void FailedRetryAndNewOutageResetCountdown()
    {
        var state = new OfflineRecovery();
        state.Observe(false, 0);
        state.Observe(false, 4000);
        Assert.Equal(10, state.SecondsLeft(4000));
        state.Observe(true, 5000);
        state.Observe(false, 6000);
        Assert.Equal(ConnectionPhase.Offline, state.Phase);
        Assert.Equal(9, state.SecondsLeft(7000));
    }
}
