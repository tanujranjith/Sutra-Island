using DynamicIsland.Windows.Infrastructure.CommandPalette;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class SettingsSearchIndexTests
{
    [Theory]
    [InlineData("quotes authors", "QuotesText")]
    [InlineData("quotes compact", "QuotePlacement")]
    [InlineData("quotes hourly", "QuoteRotation")]
    [InlineData("quotes duration", "QuoteDisplaySeconds")]
    [InlineData("quote font", "QuoteSize")]
    [InlineData("pill shape", "ApplyIslandPresetCommand")]
    [InlineData("Flow failed paste", "CopyHeldTextCommand")]
    [InlineData("Flow vocabulary", "Vocabulary")]
    [InlineData("COMPACT date", "ShowCompactDate")]
    [InlineData("LOCAL MICROPHONE", "WakeListeningEnabled")]
    [InlineData("qincludescreen", "QIncludeScreenImage")]
    public void SearchMatchesAllWordsAcrossIndexedFieldsCaseInsensitively(string query, string property)
    {
        Assert.Contains(SettingsSearchIndex.Search(query), entry => entry.Property == property);
    }

    [Theory]
    [InlineData("check for updates", "IslandUpdateButton")]
    [InlineData("app updates", "IslandUpdateButton")]
    [InlineData("API key", "QApiKey")]
    [InlineData("microphone", "Microphone")]
    [InlineData("Sutra Flow", "Enabled")]
    [InlineData("island width", "IslandWidth")]
    [InlineData("  pill  ", "ApplyIslandPresetCommand")]
    public void MatchingNamesTakePriorityOverDescriptions(string query, string property) =>
        Assert.Equal(property, SettingsSearchIndex.Search(query).First().Property);

    [Fact]
    public void SearchRequiresEveryWordAndReturnsAtMostEightResults()
    {
        Assert.Empty(SettingsSearchIndex.Search("local no-match"));
        Assert.Equal(8, SettingsSearchIndex.Search("open").Count());
    }
}
