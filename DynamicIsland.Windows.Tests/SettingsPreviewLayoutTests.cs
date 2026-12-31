using DynamicIsland.Windows.Infrastructure;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class SettingsPreviewLayoutTests
{
    [Theory]
    [InlineData(620, 410)]
    [InlineData(849, 680)]
    [InlineData(999, 900)]
    [InlineData(1000, 704)]
    [InlineData(1160, 820)]
    [InlineData(1219, 704)]
    public void NarrowLayoutKeepsTheEditorReachable(int width, int height)
    {
        var single = SettingsPreviewLayout.ForWindow(width, height, true, SettingsPreviewMode.Compact);
        var both = SettingsPreviewLayout.ForWindow(width, height, true, SettingsPreviewMode.Compare);
        Assert.Equal(0, both.SideWidth);
        Assert.InRange(both.TopHeight, single.TopHeight, height - 156);
        Assert.False(both.UsesRail);
        Assert.Equal(232, both.NavigationWidth);
    }

    [Theory]
    [InlineData(1220)]
    [InlineData(1339)]
    [InlineData(1340)]
    [InlineData(1920)]
    public void SwitchingModesKeepsTheSameSidePane(int width)
    {
        var layout = SettingsPreviewLayout.ForWindow(width, 704, true, SettingsPreviewMode.Compact);
        Assert.False(layout.UsesRail);
        Assert.Equal(232, layout.NavigationWidth);
        Assert.Equal(0, layout.TopHeight);
        Assert.InRange(layout.SideWidth, 452, width - layout.NavigationWidth - 536);
        foreach (var mode in Enum.GetValues<SettingsPreviewMode>())
            Assert.Equal(layout, SettingsPreviewLayout.ForWindow(width, 704, true, mode));
    }

    [Theory]
    [InlineData(620)]
    [InlineData(1160)]
    [InlineData(1440)]
    public void CollapseReturnsAllPreviewSpaceToThePage(int width)
    {
        var layout = SettingsPreviewLayout.ForWindow(width, 704, false, SettingsPreviewMode.Compare);
        Assert.False(layout.UsesRail);
        Assert.Equal(0, layout.SideWidth);
        Assert.Equal(0, layout.TopHeight);
    }
}
