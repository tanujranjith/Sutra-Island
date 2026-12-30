using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;

namespace DynamicIsland.Windows.Services;

internal static class IslandUpdateService
{
    internal const string ApplyArgument = "--apply-island-update";
    private const string ApprovalArgument = "--wait-for-update-approval";
    private const string CleanupArgument = "--clean-island-update";
    private const string CompletedArgument = "--island-update-completed";
    private const string ConfirmStartupArgument = "--confirm-island-update-startup";
    internal const string OpenAppUpdatesArgument = "--open-app-updates";
    private const string ExecutableAsset = "DynamicIsland.exe";
    private const string Repository = "tanujranjith/Sutra-Island";
    private const long MaximumDownloadBytes = 1024L * 1024 * 1024;
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
        DefaultRequestHeaders = { UserAgent = { new("Sutra-Island", "1.0") } }
    };

    internal static Version CurrentVersion { get; } = typeof(App).Assembly.GetName().Version!;

    internal static async Task<IslandUpdate?> CheckAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var release = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return ReadRelease(release.RootElement, CurrentVersion);
    }

    internal static IslandUpdate? ReadRelease(JsonElement release, Version current)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())
            return null;

        var tag = release.GetProperty("tag_name").GetString() ?? "";
        var match = Regex.Match(tag, @"\Av(?<version>[0-9]+\.[0-9]+\.[0-9]+)(?:\+[0-9A-Za-z.-]+)?\z");
        if (!match.Success || !Version.TryParse(match.Groups["version"].Value, out var parsed))
            throw new InvalidDataException("GitHub returned an invalid Island release version.");

        var version = new Version(parsed.Major, parsed.Minor, parsed.Build, 0);
        if (version <= current)
            return null;

        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != ExecutableAsset
                || asset.GetProperty("state").GetString() != "uploaded")
                continue;

            var expectedUrl = $"https://github.com/{Repository}/releases/download/{tag}/{ExecutableAsset}";
            var size = asset.GetProperty("size").GetInt64();
            if (asset.GetProperty("browser_download_url").GetString() == expectedUrl
                && size is > 0 and <= MaximumDownloadBytes
                && asset.TryGetProperty("digest", out var value)
                && value.GetString() is { Length: 71 } digest
                && digest.StartsWith("sha256:", StringComparison.Ordinal)
                && digest.AsSpan(7).IndexOfAnyExcept("0123456789abcdefABCDEF") == -1)
                return new IslandUpdate(version, new Uri(expectedUrl), size, Convert.FromHexString(digest.AsSpan(7)));
        }

        throw new InvalidDataException("The latest Island release does not have a verifiable Windows update yet.");
    }

    internal static async Task<StagedUpdate> StageAsync(IslandUpdate update, IProgress<int> progress)
    {
        var target = Environment.ProcessPath ?? throw new InvalidOperationException("Island's executable path is unavailable.");
        if (Path.GetFileNameWithoutExtension(target).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            || FileVersionInfo.GetVersionInfo(target).OriginalFilename != "DynamicIsland.Windows.dll")
            throw new InvalidOperationException("Run the published Windows executable to install updates.");

        var token = Guid.NewGuid();
        var stage = StagePath(target, token);
        Directory.CreateDirectory(stage);
        var download = Path.Combine(stage, ExecutableAsset);

        try
        {
            if (ReferenceEquals(update, IslandRollback.Previous) &&
                await IslandRollback.TryStageLocalAsync(download).ConfigureAwait(false))
                progress.Report(100);
            else
                await DownloadAsync(update, download, progress).ConfigureAwait(false);
            return new StagedUpdate(update, token, stage, download);
        }
        catch
        {
            CleanStage(stage);
            throw;
        }
    }

    internal sealed class StagedUpdate(IslandUpdate update, Guid token, string stage, string download) : IDisposable
    {
        private bool _consumed;

        public void Dispose()
        {
            if (!_consumed) CleanStage(stage);
            _consumed = true;
        }

        internal async Task RestartAsync()
        {
            ObjectDisposedException.ThrowIf(_consumed, this);
            // Later may leave the file on disk for hours. Hold a read lock
            // from the second digest check until Windows loads the helper.
            using var file = new FileStream(download, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            if (file.Length != update.Size ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(file).ConfigureAwait(false), update.Sha256))
                throw new InvalidDataException("The saved update changed. Download it again.");
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, ReadyEventName(token));
            using var approval = new EventWaitHandle(false, EventResetMode.ManualReset, ApprovalEventName(token));
            using var helper = Start(download, useShell: false, ApplyArgument, Environment.ProcessId.ToString(), token.ToString("N"), ApprovalArgument);
            var accepted = await Task.Run(() =>
            {
                var timeout = Stopwatch.StartNew();
                while (timeout.Elapsed < TimeSpan.FromMinutes(2))
                {
                    if (ready.WaitOne(100)) return !helper.HasExited;
                    if (helper.HasExited) return false;
                }
                return false;
            }).ConfigureAwait(false);

            if (!accepted)
            {
                // Before approval the helper cannot replace the app. Release any
                // lock on its download so the failed attempt can be cleaned up.
                try
                {
                    if (!helper.HasExited) helper.Kill();
                    helper.WaitForExit(5000);
                }
                catch (InvalidOperationException) { } // It exited before cancellation.
                catch (System.ComponentModel.Win32Exception) when (helper.HasExited) { }
                throw new UpdateHandoffException("Island is still running. Try again or download the installer from the GitHub release page.");
            }
            approval.Set();
            _consumed = true; // The helper now owns cleanup.
        }
    }

    private static async Task DownloadAsync(IslandUpdate update, string path, IProgress<int> progress)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        var cancellation = deadline.Token;
        using var response = await Http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellation)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true))
        {
            var buffer = new byte[65536];
            long total = 0;
            int lastPercent = -1;
            int read;
            while ((read = await input.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > update.Size)
                    throw new InvalidDataException("The update download is larger than expected.");

                await output.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
                hash.AppendData(buffer, 0, read);
                var percent = (int)(total * 100 / update.Size);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress.Report(percent);
                }
            }

            if (total != update.Size || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), update.Sha256))
                throw new InvalidDataException("The update download failed its SHA-256 verification.");
        }

        var file = FileVersionInfo.GetVersionInfo(path);
        if (VersionOf(file) != update.Version)
            throw new InvalidDataException("The update executable does not match the advertised version.");
    }

    // The verified download doubles as the helper, so even a portable install can replace its own executable.
    internal static int Apply(string[] args)
    {
        if (args.Length is not (3 or 4) || !int.TryParse(args[1], out var pid) ||
            !Guid.TryParseExact(args[2], "N", out var token) || (args.Length == 4 && args[3] != ApprovalArgument))
            return 2;

        // Older Island versions allow only 30 seconds for this process to start.
        // If that attempt expired, leave the running app alone. Its Settings window
        // already reports the failure and there is no active request to resume.
        if (!EventWaitHandle.TryOpenExisting(ReadyEventName(token), out var ready)) return 3;
        using var readyEvent = ready;
        EventWaitHandle? approval = null;
        if (args.Length == 4 && !EventWaitHandle.TryOpenExisting(ApprovalEventName(token), out approval)) return 3;
        using var approvalEvent = approval;

        string? target = null;
        string? backup = null;
        var handoffAccepted = false;
        var parentExited = false;
        var replaced = false;
        var log = new LoggingService();
        try
        {
            using var parent = Process.GetProcessById(pid);
            target = parent.MainModule!.FileName;
            var stage = StagePath(target, token);
            var download = Path.Combine(stage, ExecutableAsset);
            if (!string.Equals(Environment.ProcessPath, download, StringComparison.OrdinalIgnoreCase))
                return 2;

            // MainModule can resolve the path without keeping a process handle open.
            // Acquire that handle before signaling readiness. The parent may exit
            // immediately after ready.Set(), and WaitForExit must still be able to
            // wait on that same process even after its PID is gone.
            _ = parent.SafeHandle;
            readyEvent.Set();
            if (approvalEvent is not null && !approvalEvent.WaitOne(TimeSpan.FromSeconds(30))) return 3;
            handoffAccepted = true;
            log.Info($"Island update handoff accepted: previousPid={pid}, target={target}");
            parentExited = parent.WaitForExit(90_000);
            if (!parentExited)
                throw new IOException("Island did not close in time.");

            parent.Dispose();
            // Copy the large executable files after the handoff. A slow disk or
            // scan cannot delay the ready signal on a previous version of Island.
            IslandRollback.BackupPreferences($"before-update-to-{CurrentVersion.ToString(3)}");
            var pending = Path.Combine(stage, "replacement.exe");
            File.Copy(download, pending);
            backup = Path.Combine(stage, "previous.exe");
            ReplaceExecutable(pending, target, backup);
            replaced = true;
            log.Info($"Island update replaced executable: {target}");
            using var startup = new EventWaitHandle(false, EventResetMode.ManualReset, StartupEventName(token));
            StartAndConfirmUpdate(target, token, startup, log);
            IslandRollback.KeepPreviousApp(backup, log);
            // The new app removes the staging folder after this helper has exited.
            // Until startup succeeds, only the helper is allowed to remove the rollback copy.
            CleanStage(stage, removeBackup: true);
            log.FlushAsync().GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            LogFailure(ex);
            if (!handoffAccepted) return 1; // The running app reports preparation errors.
            var message = $"Island could not finish the update. {ex.Message}";
            if (parentExited && target is not null)
            {
                try
                {
                    if (replaced || (!File.Exists(target) && File.Exists(backup)))
                        ReplaceExecutable(backup!, target);
                    using var restored = Start(target, useShell: true, "--settings", CleanupArgument, token.ToString("N"));
                    if (restored.WaitForExit(1200))
                        throw new IOException($"Island exited while reopening the previous executable (exit code {restored.ExitCode}). Open it directly at {target}.");
                    if (replaced) message += "\n\nIsland restored the previous version and launched it again.";
                }
                catch (Exception restoreError)
                {
                    LogFailure(restoreError);
                    message += $"\n\nIsland could not restart. {restoreError.Message}";
                    if (File.Exists(backup))
                        message += $"\nThe previous executable is at {backup}.";
                }
            }
            System.Windows.MessageBox.Show(message, "Sutra Island update", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    private static void StartAndConfirmUpdate(string target, Guid token, EventWaitHandle startup, LoggingService log)
    {
        // An immediate exit can happen while Windows is handing off between processes.
        // Retry once while the backup is still available. A hung startup goes straight to recovery.
        Exception? failure = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            startup.Reset();
            string[] args = attempt == 0
                ? [CompletedArgument, CleanupArgument, token.ToString("N"), ConfirmStartupArgument]
                : [CompletedArgument, CleanupArgument, token.ToString("N"), ConfirmStartupArgument, OpenAppUpdatesArgument];
            using var restarted = TryStartUpdatedApp(target, args, attempt, log, ref failure);
            if (restarted is null) continue;
            if (WaitForStartup(restarted, startup))
            {
                log.Info($"Island update restart confirmed: pid={restarted.Id}, attempt={attempt + 1}, target={target}");
                return;
            }
            if (!restarted.HasExited)
            {
                try { restarted.Kill(); }
                catch (InvalidOperationException) when (restarted.HasExited) { }
                if (!restarted.WaitForExit(10_000))
                    throw new IOException("The updated Island did not stop after startup timed out.");
                throw new IOException("The updated Island did not open within 90 seconds.");
            }
            failure = new IOException($"The updated Island exited before opening (exit code {restarted.ExitCode}).");
            log.Info($"Island update restart exited: pid={restarted.Id}, attempt={attempt + 1}, code={restarted.ExitCode}");
            if (attempt == 0) Thread.Sleep(500);
        }
        throw failure ?? new IOException("The updated Island did not open.");
    }

    private static Process? TryStartUpdatedApp(string target, string[] args, int attempt, LoggingService log, ref Exception? failure)
    {
        // Use the Windows shell for the same launch path as opening the executable
        // manually. A second attempt uses direct launch if the shell path failed.
        var useShell = attempt == 0;
        try
        {
            var process = Start(target, useShell, args);
            log.Info($"Island update restart launched: pid={process.Id}, attempt={attempt + 1}, shell={useShell}");
            return process;
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.Error($"Island update restart could not launch: attempt={attempt + 1}, shell={useShell}", ex);
            failure = ex;
            return null;
        }
    }

    private static bool WaitForStartup(Process restarted, EventWaitHandle startup)
    {
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(90))
        {
            if (startup.WaitOne(200)) return !restarted.WaitForExit(750);
            if (restarted.HasExited) return false;
        }
        return false;
    }

    private static void ReplaceExecutable(string source, string target, string? backup = null)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (backup is null)
                    File.Move(source, target, overwrite: true);
                else
                    File.Replace(source, target, backup, ignoreMetadataErrors: true);
                return;
            }
            catch (Exception ex) when (backup is not null &&
                ex.HResult is unchecked((int)0x80070001) or unchecked((int)0x80070032) &&
                File.Exists(source) && File.Exists(target) && !File.Exists(backup))
            {
                // Some file systems don't implement ReplaceFile. Keep the original
                // copy-and-move path for those portable installs.
                File.Copy(target, backup);
                backup = null;
            }
            catch (Exception ex) when (attempt < 20 && ex.HResult is
                unchecked((int)0x80070005) or // Access denied while the old image is being released.
                unchecked((int)0x80070020) or // Sharing violation.
                unchecked((int)0x80070021))   // Lock violation.
            {
                Thread.Sleep(250);
            }
        }
    }

    private static void LogFailure(Exception error)
    {
        try
        {
            var log = new LoggingService();
            log.Error("Island update helper failed", error);
            log.FlushAsync().GetAwaiter().GetResult();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool TryGetRestartStage(string[] args, out Guid token, out string stage)
    {
        token = default;
        stage = "";
        var index = Array.IndexOf(args, CleanupArgument);
        if (index < 0 || index + 1 >= args.Length || !Guid.TryParseExact(args[index + 1], "N", out token)
            || Environment.ProcessPath is not { } target)
            return false;

        stage = StagePath(target, token);
        return true;
    }

    internal static bool IsCompletedUpdate(string[] args) => args.Contains(CompletedArgument) &&
        TryGetRestartStage(args, out _, out var stage) && InstalledOverOlderVersion(stage);

    internal static void ConfirmRestart(string[] args)
    {
        if (!TryGetRestartStage(args, out var token, out var stage)) return;
        var helperOwnsBackup = args.Contains(ConfirmStartupArgument);
        if (helperOwnsBackup)
        {
            if (!EventWaitHandle.TryOpenExisting(StartupEventName(token), out var startup)) return;
            using (startup) startup.Set();
        }
        _ = Task.Run(async () =>
        {
            for (var attempt = 0; attempt < 30 && Directory.Exists(stage); attempt++)
            {
                CleanStage(stage, removeBackup: !helperOwnsBackup);
                await Task.Delay(1000).ConfigureAwait(false);
            }
        });
    }

    internal static void ScheduleStaleStageCleanup(LoggingService log)
    {
        if (Infrastructure.AppDataPaths.IsPreview || Environment.ProcessPath is not { } executable) return;
        _ = Task.Run(() =>
        {
            try
            {
                foreach (var stage in Directory.EnumerateDirectories(Path.GetDirectoryName(executable)!, ".sutra-update-*"))
                    CleanAbandonedStage(stage);
            }
            catch (IOException ex) { log.Debug($"Could not inspect abandoned update folders: {ex.Message}"); }
            catch (UnauthorizedAccessException ex) { log.Debug($"Could not inspect abandoned update folders: {ex.Message}"); }
        });
    }

    private static void CleanAbandonedStage(string stage)
    {
        const string prefix = ".sutra-update-";
        if (!Guid.TryParseExact(Path.GetFileName(stage).AsSpan(prefix.Length), "N", out _) ||
            (File.GetAttributes(stage) & FileAttributes.ReparsePoint) != 0)
            return;

        var cutoff = DateTime.UtcNow.AddDays(-1);
        if (Directory.GetLastWriteTimeUtc(stage) > cutoff ||
            File.Exists(Path.Combine(stage, "previous.exe")))
            return; // A staged rollback copy may still be needed.

        foreach (var entry in Directory.EnumerateFileSystemEntries(stage))
        {
            if (Path.GetFileName(entry) is not (ExecutableAsset or "replacement.exe") ||
                File.GetLastWriteTimeUtc(entry) > cutoff ||
                (File.GetAttributes(entry) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                return;
        }
        CleanStage(stage);
    }

    private static bool InstalledOverOlderVersion(string stage)
    {
        try
        {
            var previous = FileVersionInfo.GetVersionInfo(Path.Combine(stage, "previous.exe"));
            return VersionOf(previous) is { Major: > 0 } version && version < CurrentVersion;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static Version VersionOf(FileVersionInfo file) =>
        new(file.FileMajorPart, file.FileMinorPart, file.FileBuildPart, file.FilePrivatePart);

    private static string StagePath(string target, Guid token) =>
        Path.Combine(Path.GetDirectoryName(target)!, $".sutra-update-{token:N}");

    private static string ReadyEventName(Guid token) => $@"Local\SutraIsland.UpdateReady.{token:N}";
    private static string ApprovalEventName(Guid token) => $@"Local\SutraIsland.UpdateApproval.{token:N}";
    private static string StartupEventName(Guid token) => $@"Local\SutraIsland.UpdateStartup.{token:N}";

    private static Process Start(string executable, bool useShell, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = useShell,
            WindowStyle = ProcessWindowStyle.Normal,
            WorkingDirectory = Path.GetDirectoryName(executable)!
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        return Process.Start(start) ?? throw new IOException("Windows could not start Island.");
    }

    private static void CleanStage(string stage, bool removeBackup = false)
    {
        try
        {
            // The helper is still running out of the download, which may be locked.
            if (removeBackup)
                File.Delete(Path.Combine(stage, "previous.exe"));
            File.Delete(Path.Combine(stage, ExecutableAsset));
            File.Delete(Path.Combine(stage, "replacement.exe"));
            Directory.Delete(stage);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class UpdateHandoffException(string message) : IOException(message);
