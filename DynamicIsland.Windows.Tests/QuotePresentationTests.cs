using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class QuotePresentationTests
{
    [Theory]
    [InlineData("Remember this", "")]
    [InlineData("Two | halves", "A | B")]
    [InlineData("Keep | this | text", "Jane")]
    public void EditorRoundTripsTextAndOptionalAuthor(string text, string author)
    {
        var item = new QuoteItem(text, author);
        Assert.Equal(item, QuoteItem.Parse(item.Serialize()));
        Assert.Equal(item, Create(item.Serialize(), QuoteRotation.Static).Current);
    }

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    private static QuotePresentation Create(string text = "First | A\nSecond | B",
        QuoteRotation rotation = QuoteRotation.EveryMinute, QuotePlacement placement = QuotePlacement.Both, int seconds = 0)
    {
        var quotes = new QuotePresentation();
        quotes.Configure(At(0), text, placement, rotation, seconds);
        quotes.Update(At(0), expanded: false, blocked: false);
        return quotes;
    }

    [Theory]
    [InlineData(QuoteRotation.EveryMinute, 60)]
    [InlineData(QuoteRotation.Every5Minutes, 300)]
    [InlineData(QuoteRotation.Every15Minutes, 900)]
    [InlineData(QuoteRotation.Every30Minutes, 1800)]
    [InlineData(QuoteRotation.EveryHour, 3600)]
    public void SingleQuoteBrieflyReappearsOnEveryInterval(QuoteRotation rotation, int seconds)
    {
        var q = Create("Quiet | Maya", rotation);
        Assert.False(q.Visible);
        Assert.Equal(At(seconds), q.NextDeadline);
        q.Update(At(seconds), false, false);
        Assert.True(q.Visible);
        Assert.Equal(At(seconds + 5), q.NextDeadline);
        q.Update(At(seconds + 5), false, false);
        Assert.False(q.Visible);
        Assert.Equal(At(seconds * 2), q.NextDeadline);
        q.Update(At(seconds * 2), false, false);
        Assert.True(q.Visible);
        Assert.Equal(new QuoteItem("Quiet", "Maya"), q.Current);
    }

    [Theory]
    [InlineData("A", 0, 5)]
    [InlineData("A", -5, 5)]
    [InlineData("A", 1, 5)]
    [InlineData("A", 16, 16)]
    [InlineData("A", 45, 30)]
    [InlineData("1 2 3 4 5 6 7 8 9 10 11 12 13\t14 15 16 17 18", 0, 7)]
    [InlineData("1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 21 22 23 24 25 26 27 28 29 30 31", 0, 10)]
    public void DurationIsBoundedAndDependsOnWordCountUnlessOverridden(string text, int configured, int seconds) =>
        Assert.Equal(At(seconds), QuotePresentation.ReadingTime(text, configured));

    [Fact]
    public void DisabledOrEmptyListDisarmsAndRemovesPreviouslyDisplayedText()
    {
        var q = Create();
        q.Update(At(60), false, false);
        q.Configure(At(61), "Hidden", QuotePlacement.Off, QuoteRotation.EveryMinute, 5);
        Assert.False(q.Visible);
        Assert.Null(q.Current);
        Assert.Null(q.NextDeadline);
        q.Configure(At(62), "  \n |Author only\n ", QuotePlacement.Both, QuoteRotation.EveryHour, 0);
        Assert.False(q.Enabled);
        Assert.Null(q.NextDeadline);
    }

    [Fact]
    public void ReadingPreservesRemainingTimeAndCannotAdvanceWhileHeld()
    {
        var q = Create(seconds: 10);
        q.Update(At(60), false, false);
        q.SetReading(At(63), true);
        q.SetReading(At(65), true);
        Assert.Equal(At(120), q.NextDeadline);
        q.Update(At(120), false, false);
        Assert.True(q.Visible);
        Assert.Equal("First", q.Current?.Text);
        q.SetReading(At(124), false);
        q.SetReading(At(125), false);
        Assert.Equal(At(131), q.NextDeadline);
        q.Update(At(131), false, false);
        Assert.False(q.Visible);
        Assert.Equal(At(180), q.NextDeadline);
    }

    [Fact]
    public void ABlockedSlotIsSkippedAndPriorityInterruptsEvenDuringReadMore()
    {
        var q = Create();
        q.Update(At(60), false, true);
        q.Update(At(62), false, false);
        Assert.False(q.Visible);
        q.Update(At(120), false, false);
        Assert.Equal("First", q.Current?.Text);
        q.SetReading(At(121), true);
        q.Update(At(122), false, true);
        Assert.False(q.Visible);
        q.SetReading(At(123), false);
        q.Update(At(124), false, false);
        Assert.False(q.Visible);
        Assert.Equal(At(180), q.NextDeadline);
        q.Update(At(180), false, false);
        Assert.Equal("Second", q.Current?.Text);
    }

    [Fact]
    public void ExpandedOnlySkipsCompactSlotsAndDismissesWhenCollapsed()
    {
        var q = Create(placement: QuotePlacement.Expanded);
        q.Update(At(60), false, false);
        q.Update(At(70), true, false, modeChanged: true);
        Assert.False(q.Visible);
        q.Update(At(120), true, false);
        Assert.True(q.Visible);
        q.Update(At(121), false, false, modeChanged: true);
        Assert.False(q.Visible);
    }

    [Fact]
    public void StaticAndExpandModesHaveNoTimerAndYieldToOtherActivities()
    {
        var fixedQuote = Create("  Hello | Ada | UK \r\nWorld", QuoteRotation.Static);
        Assert.True(fixedQuote.Visible);
        Assert.Equal(new QuoteItem("Hello", "Ada | UK"), fixedQuote.Current);
        fixedQuote.Update(At(1000), true, false, modeChanged: true);
        Assert.Equal("Hello", fixedQuote.Current?.Text);
        fixedQuote.Update(At(1001), true, true);
        Assert.False(fixedQuote.Visible);
        fixedQuote.Update(At(1002), true, false);
        Assert.True(fixedQuote.Visible);
        Assert.Null(fixedQuote.NextDeadline);
        var onOpen = Create(rotation: QuoteRotation.EveryExpand, placement: QuotePlacement.Compact);
        onOpen.Update(At(1), true, false, modeChanged: true);
        Assert.False(onOpen.Visible);
        onOpen.Update(At(2), false, false, modeChanged: true);
        Assert.True(onOpen.Visible);
        Assert.Equal("Second", onOpen.Current?.Text);
        Assert.Null(onOpen.NextDeadline);
    }

    [Fact]
    public void ReapplyingUnchangedSettingsDoesNotDelayRotationOrRestartDismissal()
    {
        var q = Create("Try");
        q.Configure(At(59), "Try", QuotePlacement.Both, QuoteRotation.EveryMinute, 0);
        Assert.Equal(At(60), q.NextDeadline);
        q.Update(At(60), false, false);
        q.Configure(At(64), "Try", QuotePlacement.Both, QuoteRotation.EveryMinute, 0);
        Assert.True(q.Visible);
        Assert.Equal(At(65), q.NextDeadline);
        q.Dismiss();
        Assert.False(q.Visible);
        Assert.Equal(At(120), q.NextDeadline);
    }

    [Fact]
    public void ResumeFromSleepAndFocusedControlsSkipSlotsWithoutCatchUp()
    {
        var q = Create();
        q.Update(At(301), false, false);
        Assert.False(q.Visible);
        Assert.Equal(At(360), q.NextDeadline);
        q.Update(At(360), false, false, interacting: true);
        Assert.False(q.Visible);
        q.Update(At(420), false, false);
        Assert.True(q.Visible);
        q.Update(At(421), false, false, interacting: true);
        Assert.True(q.Visible);
    }
}
