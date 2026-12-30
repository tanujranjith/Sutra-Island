using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class MediaPresentationTests
{
    private static readonly byte[] SharedArtwork = new byte[] { 1, 2, 3 };
    private static MediaInfo Base => new()
    {
        Title = "Song A",
        Artist = "Artist X",
        Album = "Album 1",
        SourceAppId = "Spotify.exe",
        SourceAppName = "Spotify",
        PlaybackState = MediaPlaybackState.Playing,
        CanPlayPause = true, CanPrevious = true, CanNext = true, CanSeek = true,
        Duration = TimeSpan.FromSeconds(180),
        Position = TimeSpan.FromSeconds(10),
        IsExplicit = false,
        Artwork = SharedArtwork,
        UpdatedAt = DateTimeOffset.Now
    };

    [Fact]
    public void PositionOnly_DoesNotTriggerPresentationChange()
    {
        var prev = Base;
        var curr = Base with { Position = TimeSpan.FromSeconds(12), UpdatedAt = DateTimeOffset.Now.AddSeconds(1) };
        Assert.False(MediaPresentation.HasPresentationChanged(prev, curr));
        Assert.True(MediaPresentation.IsPositionOnlyChange(prev, curr));
    }

    [Fact]
    public void TitleChange_TriggersPresentationChange()
    {
        var prev = Base;
        var curr = Base with { Title = "Song B" };
        Assert.True(MediaPresentation.HasPresentationChanged(prev, curr));
    }

    [Fact]
    public void ArtistChange_TriggersPresentationChange()
    {
        var prev = Base;
        var curr = Base with { Artist = "Artist Y" };
        Assert.True(MediaPresentation.HasPresentationChanged(prev, curr));
    }

    [Fact]
    public void PlaybackStateChange_TriggersPresentationChange()
    {
        var prev = Base;
        var curr = Base with { PlaybackState = MediaPlaybackState.Paused };
        Assert.True(MediaPresentation.HasPresentationChanged(prev, curr));
    }

    [Fact]
    public void DurationChange_TriggersPresentationChange()
    {
        var prev = Base;
        var curr = Base with { Duration = TimeSpan.FromSeconds(200) };
        Assert.True(MediaPresentation.HasPresentationChanged(prev, curr));
    }

    [Fact]
    public void ArtworkReferenceChange_TriggersPresentationChange()
    {
        var prev = Base;
        var curr = Base with { Artwork = new byte[] { 1, 2, 3 } }; // different instance, same bytes
        Assert.True(MediaPresentation.HasPresentationChanged(prev, curr));
    }

    [Fact]
    public void SameArtworkReference_DoesNotTrigger()
    {
        var art = new byte[] { 9, 9, 9 };
        var prev = Base with { Artwork = art };
        var curr = Base with { Artwork = art };
        Assert.False(MediaPresentation.HasPresentationChanged(prev, curr));
    }

    [Fact]
    public void SourceAppChange_TriggersPresentationChange()
    {
        var prev = Base;
        var curr = Base with { SourceAppId = "chrome.exe", SourceAppName = "Chrome" };
        Assert.True(MediaPresentation.HasPresentationChanged(prev, curr));
    }

    [Fact]
    public void CanSeekChange_TriggersPresentationChange()
    {
        var prev = Base;
        var curr = Base with { CanSeek = false };
        Assert.True(MediaPresentation.HasPresentationChanged(prev, curr));
    }

    [Fact]
    public void MultilineVideoCaptionCannotAddRowsToPlayer()
    {
        const string raw = "  First line.\r\n\r\nA very long post\n\nHis answer:\u2028Next paragraph.  ";
        var media = Base with { Title = raw, Artist = "Channel\u2029Name", SourceAppName = "Microsoft\tEdge" };
        Assert.Equal("First line. A very long post His answer: Next paragraph.", media.DisplayTitle);
        Assert.Equal("Microsoft Edge  |  Channel Name", media.DisplayArtist);
        Assert.Equal(raw, media.Title);
    }

    [Fact]
    public void BlankTitleUsesSingleLineSourceAndOmitsEmptyArtist()
    {
        var media = Base with { Title = "\r\n", SourceAppName = "Web\u0085Player", Artist = "\t" };
        Assert.Equal("Web Player", media.DisplayTitle);
        Assert.Equal("Web Player", media.DisplayArtist);
    }

    [Theory]
    [InlineData("🎧")]
    [InlineData("e\u0301")]
    [InlineData("👩‍💻")]
    public void OversizeCaptionIsBoundedWithoutSplittingGraphemes(string cluster)
    {
        string prefix = new('x', 510);
        var media = Base with { Title = prefix + cluster + new string('x', 10000) };
        Assert.Equal(prefix + "…", media.DisplayTitle);
        Assert.Equal(cluster, (media with { Title = cluster }).DisplayTitle);
    }
}
