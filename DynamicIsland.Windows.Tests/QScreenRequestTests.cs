using DynamicIsland.Q.Core;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class QScreenRequestTests
{
    [Theory]
    [InlineData("look at my screen")]
    [InlineData("Can you look at the screen and explain this?")]
    [InlineData("Hey Sutra, check my screen")]
    [InlineData("Please analyze this display")]
    public void DirectRequestsAreRecognized(string prompt) => Assert.True(QScreenRequest.IsExplicit(prompt));

    [Theory]
    [InlineData("do not look at my screen")]
    [InlineData("how do I stop someone from looking at my screen?")]
    [InlineData("What is a screen?")]
    [InlineData("summarize the pasted text")]
    [InlineData("Can you explain how to check my screen?")]
    [InlineData("check my screen protector")]
    [InlineData("Look at my screen but don't capture it")]
    public void OrdinaryAndNegativeRequestsDoNotCapture(string prompt) => Assert.False(QScreenRequest.IsExplicit(prompt));
}
