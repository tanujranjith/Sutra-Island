using System.IO;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;

namespace DynamicIsland.Windows.Infrastructure;

internal enum TrayAction { Open, CopyPath, CopyLink, ShowInFolder, Remove }

internal static class TrayActions
{
    internal static IReadOnlyList<TrayAction> For(TrayItem item)
    {
        if (item.Kind == TrayItemKind.Link)
            return WorkspaceTransferService.TryDownloadUri(item.Value, out _)
                ? [TrayAction.Open, TrayAction.CopyLink, TrayAction.Remove]
                : [TrayAction.Remove];

        if (item.Kind is not (TrayItemKind.File or TrayItemKind.Screenshot or TrayItemKind.Folder) ||
            string.IsNullOrWhiteSpace(item.Value) || !Path.IsPathFullyQualified(item.Value))
            return [TrayAction.Remove];

        // Preserve the stored path even when a drive has been disconnected.
        var exists = item.Kind == TrayItemKind.Folder ? Directory.Exists(item.Value) : File.Exists(item.Value);
        return exists
            ? [TrayAction.Open, TrayAction.CopyPath, TrayAction.ShowInFolder, TrayAction.Remove]
            : [TrayAction.CopyPath, TrayAction.Remove];
    }

    // A new drop can replace or reorder items during the merge animation.
    internal static int IndexOfOriginal(IList<TrayItem> items, TrayItem target)
    {
        for (int i = 0; i < items.Count; i++)
            if (ReferenceEquals(items[i], target)) return i;
        return -1;
    }

    internal static async Task RemoveAsync(IList<TrayItem> items, TrayItem target, Func<Task> save)
    {
        int index = IndexOfOriginal(items, target);
        if (index < 0) return;
        items.RemoveAt(index);
        try { await save(); }
        catch
        {
            if (!items.Contains(target)) items.Insert(Math.Min(index, items.Count), target);
            throw;
        }
    }
}
