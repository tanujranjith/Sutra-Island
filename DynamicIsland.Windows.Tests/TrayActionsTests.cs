using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public class TrayActionsTests
{
    [Theory]
    [InlineData(TrayItemKind.File)]
    [InlineData(TrayItemKind.Screenshot)]
    [InlineData(TrayItemKind.Folder)]
    public async Task RemovingAReferencePreservesOriginal(TrayItemKind kind)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "test item.txt");
            await File.WriteAllTextAsync(path, "original");
            var item = new TrayItem(kind, kind == TrayItemKind.Folder ? directory.FullName : path, "item");
            var items = new List<TrayItem> { item };
            Assert.Equal([TrayAction.Open, TrayAction.CopyPath, TrayAction.ShowInFolder, TrayAction.Remove], TrayActions.For(item));
            var writes = 0;
            await TrayActions.RemoveAsync(items, item, () => { Assert.Empty(items); writes++; return Task.CompletedTask; });
            Assert.Empty(items);
            Assert.Equal(1, writes);
            Assert.Equal("original", await File.ReadAllTextAsync(path));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void LinkAndPathActionsAreDistinct()
    {
        var link = new TrayItem(TrayItemKind.Link, "https://example.org/file", "web");
        Assert.Equal([TrayAction.Open, TrayAction.CopyLink, TrayAction.Remove], TrayActions.For(link));
        Assert.Equal([TrayAction.Remove], TrayActions.For(link with { Value = "file:///bad" }));
        Assert.Equal([TrayAction.Remove], TrayActions.For(link with { Kind = TrayItemKind.File, Value = "relative" }));
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Assert.Equal([TrayAction.CopyPath, TrayAction.Remove], TrayActions.For(new TrayItem(TrayItemKind.File, missing, "gone")));
    }

    [Fact]
    public async Task StaleTargetDoesNotRemoveReplacement()
    {
        var item = new TrayItem(TrayItemKind.File, "file", "name");
        var items = new List<TrayItem> { item with { } };
        await TrayActions.RemoveAsync(items, item, () => throw new InvalidOperationException());
        Assert.Single(items);
    }

    [Fact]
    public async Task SaveFailureRestoresRemovedItem()
    {
        var item = new TrayItem(TrayItemKind.Folder, "folder", "folder");
        var items = new List<TrayItem> { item };
        await Assert.ThrowsAsync<IOException>(() => TrayActions.RemoveAsync(items, item, () => throw new IOException()));
        Assert.Same(item, Assert.Single(items));
    }
}
