using System.IO;
using System.Security.Cryptography;
using DynamicIsland.Windows.Infrastructure;

namespace DynamicIsland.Windows.Services;

// Pin the actual, previously published stable asset. A rollback must never trust
// a cached executable or a release URL supplied by an editable preference.
internal static class IslandRollback
{
    internal static readonly IslandUpdate Previous = IslandUpdateService.CurrentVersion > new Version(2, 2, 6, 0)
        ? new(new Version(2, 2, 6, 0),
            new Uri("https://github.com/tanujranjith/Sutra-Island/releases/download/v2.2.6/DynamicIsland.exe"),
            237956895, Convert.FromHexString("0f0fadafa09c0ca5f34841bb2917d8558d87e9839eb81405d3e92915317e2f38"))
        : new(new Version(2, 2, 5, 0),
        new Uri("https://github.com/tanujranjith/Sutra-Island/releases/download/v2.2.5/DynamicIsland.exe"),
        237924127, Convert.FromHexString("e3dbd48cda656f2717de5c284021c11bc40b127f3e214e1726e4a7813538f8ff"));

    private static string Folder => Path.Combine(AppDataPaths.Root, "Recovery");
    private static string PreviousApp => Path.Combine(Folder, $"SutraIsland-{Previous.Version.ToString(3)}.exe");

    internal static void BackupPreferences(string name)
    {
        var source = Path.Combine(AppDataPaths.Root, "settings.json");
        if (!File.Exists(source)) return;
        Directory.CreateDirectory(Folder);
        var destination = Path.Combine(Folder, $"{name}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.json");
        File.Copy(source, destination);
    }

    internal static void KeepPreviousApp(string backup, LoggingService log)
    {
        // Lack of cache space must not undo a successful startup. The same
        // pinned asset can also be downloaded from GitHub.
        try
        {
            using (var input = File.OpenRead(backup))
            {
                if (input.Length != Previous.Size ||
                    !CryptographicOperations.FixedTimeEquals(SHA256.HashData(input), Previous.Sha256)) return;
            }
            Directory.CreateDirectory(Folder);
            File.Move(backup, PreviousApp, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Debug($"Rollback cache unavailable: {ex.Message}");
        }
    }

    internal static async Task<bool> TryStageLocalAsync(string destination)
    {
        if (!File.Exists(PreviousApp)) return false;
        try
        {
            await using var input = new FileStream(PreviousApp, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            if (input.Length != Previous.Size ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(input).ConfigureAwait(false), Previous.Sha256))
                return false;
            input.Position = 0;
            await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await input.CopyToAsync(output).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(destination)) throw;
            return false;
        }
    }
}
