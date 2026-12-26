using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Flow;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class FlowToolsTests
{
    [Theory]
    [InlineData("music.apple.com","Apple Music")]
    [InlineData("www.youtube.com","YouTube")]
    [InlineData("music.youtube.com","YouTube Music")]
    [InlineData("youtube.com.example.org","youtube.com.example.org")]
    [InlineData("notyoutube.com","notyoutube.com")]
    public void DomainsRespectBoundaries(string domain,string expected)=>Assert.Equal(expected,BrowserBridge.Label(domain));

    [Theory]
    [InlineData("Meet Monday, actually Tuesday.","Meet Tuesday.")]
    [InlineData("Send it to John, wait, send it to Sarah.","Send it to Sarah.")]
    [InlineData("I actually like Tuesday.","I actually like Tuesday.")]
    [InlineData("Keep this. Remove this. Delete the last sentence.","Keep this.")]
    public void LocalCorrections(string raw,string expected)=>Assert.Equal(expected,FlowWriting.Correct(raw));
    [Theory]
    [InlineData("Apply", "Ready?")]
    [InlineData("Original", "um ready question mark")]
    public void CleanupInsertsOnlyTheChosenVersion(string choice, string expected) =>
        Assert.Equal(expected, FlowWriting.ChooseCleanup(choice, "um ready question mark", "Ready?"));

    [Theory]
    [InlineData("Cancel")]
    [InlineData("Retry")]
    [InlineData("Copy")]
    [InlineData("")]
    public void DismissingCleanupCannotInsertText(string choice) =>
        Assert.Throws<OperationCanceledException>(() => FlowWriting.ChooseCleanup(choice, "raw", "clean"));

    [Theory]
    [InlineData("Hold", false, true, true, false)]
    [InlineData("Hands-free", false, true, false, true)]
    [InlineData("Hands-free", true, false, true, false)]
    [InlineData("Hands-free", false, null, true, false)]
    [InlineData("Hands-free", true, null, false, true)]
    [InlineData("Writing", false, false, true, true)]
    [InlineData("Write", true, true, false, false)]
    [InlineData("Edit", false, true, false, false)]
    public void PreviewFollowsModeAndInheritsLegacyDefaults(string mode, bool hold, bool? handsFree, bool writing, bool expected)
        => Assert.Equal(expected, FlowWriting.PreviewEnabled(mode, hold, handsFree, writing));

    [Fact]
    public void SnippetsPreserveLineBreaksAndEquals()
    {
        var entry=Assert.Single(FlowWriting.Pairs("signature=Best,\\nA=B\nmalformed\n"));
        Assert.Equal("Best,\nA=B",entry.Value);
    }
    [Fact]
    public void UnlockedTypingDoesNotCancelLongHold()
    {
        var gate=new FlowKeyGate(()=>true){LockKeys=false};
        gate.OnKey(FlowKeyGate.VkRightCtrl,true,1000);
        Assert.Equal(new FlowKeyGate.Decision(FlowKeyGate.Signal.None,false),gate.OnKey(65,true,1500));
        Assert.Equal(FlowKeyGate.Signal.Cancelled,gate.OnKey(FlowKeyGate.VkEscape,true,1550).Signal);
    }
}
