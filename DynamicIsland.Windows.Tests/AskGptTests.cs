using DynamicIsland.Windows.Infrastructure.CommandPalette;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class AskGptTests
{
    [Fact]
    public void RecognizesEdgeComposerWithoutDomIds()
    {
        Assert.True(AskGpt.IsComposer("", "Ask ChatGPT", "ProseMirror ProseMirror-focused"));
        Assert.True(AskGpt.IsComposer("prompt-textarea", "", ""));
        Assert.False(AskGpt.IsComposer("", "Search", "ProseMirror"));
        Assert.False(AskGpt.IsComposer("", "Ask ChatGPT", "OtherProseMirror"));
        Assert.True(AskGpt.IsSendButton("", "Send", "size-token-button-composer bg-composer-primary"));
        Assert.True(AskGpt.IsSendButton("composer-submit-button", "Send prompt", ""));
        Assert.False(AskGpt.IsSendButton("", "Send", ""));
        Assert.False(AskGpt.IsSendButton("", "Stop", "size-token-button-composer"));
    }

    [Theory]
    [InlineData("Ask GPT, explain this.", "explain this.")]
    [InlineData("Ask ChatGPT: what is 5 + 2?", "what is 5 + 2?")]
    [InlineData("ASK CHAT G P T, summarize", "summarize")]
    [InlineData("Ask G.P.T. Why?", "Why?")]
    [InlineData("Ask GPT.", "")]
    public void SpokenPrefix(string input, string question)
    {
        Assert.True(AskGpt.TryParse(input,true,out var result));
        Assert.Equal(question,result);
    }

    [Theory]
    [InlineData("What did I ask GPT?")]
    [InlineData("Ask GPTs to answer")]
    [InlineData("GPT help me")]
    [InlineData("ask screen what is this?")]
    [InlineData("ask why")]
    public void DoesNotHijackOtherSpeech(string input) => Assert.False(AskGpt.TryParse(input,true,out _));

    [Theory]
    [InlineData("gpt")]
    [InlineData("ask chatgpt")]
    [InlineData("ask gpt")]
    public void Palette(string alias)
    {
        string input = alias + " explain this";
        Assert.True(AskGpt.TryParse(input,false,out var question));
        Assert.Equal("explain this",question);
        Assert.Equal(PaletteCommand.AskGpt, CommandCatalog.Match(input)!.Command.Id);
    }

    [Fact]
    public void OnlyNewDocumentCanReceiveText()
    {
        var expected = new Uri("https://chatgpt.com/#sutra-123");
        Assert.True(AskGpt.IsDestination(expected.AbsoluteUri,expected));
        foreach(var url in new[]{"https://chatgpt.com/","http://chatgpt.com/#sutra-123","https://chatgpt.com.example.com/#sutra-123",
            "https://chatgpt.com/c/1#sutra-123","https://chatgpt.com/#sutra-456","https://chatgpt.com/?q=x#sutra-123"})
            Assert.False(AskGpt.IsDestination(url,expected));
    }

    [Fact]
    public void SendRequiresCompleteDraft()
    {
        var prompt=AskGpt.Prompt("Explain", "Some text");
        Assert.Contains("Some text",prompt);
        Assert.True(AskGpt.MatchesDraft(prompt.Replace("\n","\r\n"),prompt));
        Assert.False(AskGpt.MatchesDraft("Explain",prompt));
        Assert.False(AskGpt.MatchesDraft(null,prompt));
        Assert.False(AskGpt.MatchesDraft("",""));
        Assert.Equal("Hello",AskGpt.Prompt("Hello",null));
        Assert.StartsWith("Explain this selection.",AskGpt.Prompt("","abc"));
    }
}
