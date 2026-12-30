using DynamicIsland.Windows.Infrastructure;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class SettingsPreviewLayoutTests
{
    [Theory]
    [InlineData(620, 410)]
    [InlineData(849, 680)]
    [InlineData(999, 900)]
    public void NarrowLayoutKeepsTheEditorReachable(int width, int height)
    {
        var single = SettingsPreviewLayout.ForWindow(width, height, true, SettingsPreviewMode.Compact);
        var both = SettingsPreviewLayout.ForWindow(width, height, true, SettingsPreviewMode.Compare);
        Assert.Equal(0, both.SideWidth);
        Assert.InRange(both.TopHeight, single.TopHeight, height - 156);
        Assert.False(both.UsesRail);
    }

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1160, true)]
    [InlineData(1339, true)]
    [InlineData(1340, false)]
    [InlineData(1920, false)]
    public void SwitchingModesKeepsTheSameSidePane(int width, bool rail)
    {
        var layout = SettingsPreviewLayout.ForWindow(width, 704, true, SettingsPreviewMode.Compact);
        Assert.Equal(rail, layout.UsesRail);
        Assert.Equal(0, layout.TopHeight);
        Assert.InRange(layout.SideWidth, 500, width - layout.NavigationWidth - 420);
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
