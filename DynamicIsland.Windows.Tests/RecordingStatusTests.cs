using DynamicIsland.Windows.Services;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class RecordingStatusTests
{
    [Fact]
    public void OnlyRecordingEventsChangeIndicator()
    {
        const string start="11:15:20.380: ==== Recording Start ===============================================";
        const string stop="11:21:18.202: ==== Recording Stop ================================================";
        Assert.False(RecordingStatus.IsRecording(["OBS Studio", "==== Streaming Start ===="]));
        Assert.True(RecordingStatus.IsRecording([start,"==== Streaming Stop ===="]));
        Assert.False(RecordingStatus.IsRecording([start,stop]));
        Assert.True(RecordingStatus.IsRecording([start,stop,start]));
        Assert.False(RecordingStatus.IsRecording([start,"==== Shutting down ===="]));
    }
}
