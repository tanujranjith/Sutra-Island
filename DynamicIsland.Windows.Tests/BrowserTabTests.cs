using DynamicIsland.Windows.Services;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class BrowserTabTests
{
    [Fact]
    public void PlayingBackgroundTabWinsOverSilentMatch() =>
        Assert.Equal("Apple Music", BrowserBridge.MatchTabs(
            ["Example - YouTube", "Example — Apple Music - Audio playing"], "Example"));

    [Fact]
    public void TwoPlayingSitesRequireDisambiguation()
    {
        string[] tabs = ["One song - YouTube - Audio playing", "Other song - Apple Music - Audio playing"];
        Assert.Null(BrowserBridge.MatchTabs(tabs, null));
        Assert.Equal("YouTube", BrowserBridge.MatchTabs(tabs, "One song"));
    }

    [Fact]
    public void MutedOrUnknownTabsDoNotImplyPlayback()
    {
        Assert.Null(BrowserBridge.MatchTabs(["Example - YouTube - Audio muted"], "Example"));
        Assert.Null(BrowserBridge.MatchTabs(["Example - YouTube", "Other - Audio playing"], "Example"));
        Assert.Null(BrowserBridge.MatchTabs(["Example - YouTube"], "Different song"));
    }

    [Theory]
    [InlineData("Song title - YouTube Music", "YouTube Music")]
    [InlineData("Song title on Apple Music", "Apple Music")]
    [InlineData("Song title • Spotify", "Spotify")]
    public void MediaTitleCanIdentifySiteWithoutAudioBadge(string tab, string site) =>
        Assert.Equal(site, BrowserBridge.MatchTabs([tab], "Song title"));

    [Fact]
    public void ConflictingTitleMatchesFallBackToBrowser() =>
        Assert.Null(BrowserBridge.MatchTabs(["Song title - YouTube", "Song title - Spotify"], "Song title"));
}
