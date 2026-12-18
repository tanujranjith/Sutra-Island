using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
namespace DynamicIsland.Windows.Services.Q;

/// <summary>JSON-RPC client for the official Codex app-server. OAuth credentials remain owned by Codex.</summary>
public sealed class CodexAppServerClient : IAsyncDisposable
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);
    private readonly object _gate = new();
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private sealed record PendingRequest(Process Owner, TaskCompletionSource<JsonElement> Completion);
    private readonly ConcurrentDictionary<int, PendingRequest> _pending = new();
    private readonly string _clientVersion;
    private readonly CodexRuntimeResolver _runtimeResolver;
    private readonly CodexThreadLedger _threadLedger;
    private readonly LoggingService? _log;
    private Process? _process;
    private StreamWriter? _writer;
    private Task? _readerTask;
    private int _nextId;
    private volatile bool _initialized;
    private volatile bool _disposed;
    private Action<JsonElement>? _notification;

    public CodexAppServerClient(string clientVersion = "1.0.6", CodexRuntimeResolver? runtimeResolver = null,
        LoggingService? log = null, CodexThreadLedger? threadLedger = null)
    {
        _clientVersion = clientVersion;
        _runtimeResolver = runtimeResolver ?? new CodexRuntimeResolver();
        _threadLedger = threadLedger ?? new CodexThreadLedger();
        _log = log;
    }

    public bool IsRunning { get { lock (_gate) return _process is { HasExited: false }; } }
    public CodexRuntimeInfo? RuntimeInfo { get; private set; }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (Infrastructure.AppDataPaths.IsPreview) throw new InvalidOperationException("Codex is disabled in the isolated preview.");
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_initialized && IsRunning) return;
        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_initialized && IsRunning) return;
            StopProcess();
            // Discovery and bundled-runtime checksums can touch large executables.
            // An uncontended semaphore does not move this work off the caller's UI thread.
            var resolved = await Task.Run(_runtimeResolver.Resolve, cancellationToken).ConfigureAwait(false);
            var runtime = await ValidateRuntimeAsync(resolved, cancellationToken).ConfigureAwait(false);
            ObjectDisposedException.ThrowIf(_disposed, this);
            RuntimeInfo = runtime;
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = runtime.ExecutablePath,
                    Arguments = "app-server --listen stdio://",
                    WorkingDirectory = Path.GetDirectoryName(runtime.ExecutablePath) ?? AppContext.BaseDirectory,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                },
                EnableRaisingEvents = true
            };
            try
            {
                if (!process.Start()) throw new CodexAppServerException(CodexFailureKind.ServerExited, "Unable to start the Codex service.");
                process.Exited += (_, _) => OnProcessExited(process);
                lock (_gate)
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    _process = process;
                    _writer = process.StandardInput;
                    _readerTask = ReadLoopAsync(process, process.StandardOutput, process.StandardError);
                }
            }
            catch
            {
                lock (_gate)
                    if (ReferenceEquals(_process, process)) { _process = null; _writer = null; _initialized = false; }
                try { if (!process.HasExited) process.Kill(true); } catch { }
                process.Dispose();
                throw;
            }
            try
            {
                await SendRequestCoreAsync("initialize", new
                {
                    clientInfo = new { name = "sutra_island", title = "Sutra Island", version = _clientVersion }
                }, cancellationToken).ConfigureAwait(false);
                await SendNotificationAsync("initialized", new { }, cancellationToken).ConfigureAwait(false);
                lock (_gate)
                {
                    if (!ReferenceEquals(_process, process) || process.HasExited)
                        throw new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex service stopped during initialization.");
                    _initialized = true;
                }
                _log?.Info($"Codex service started: source={runtime.Source}, version={runtime.Version ?? "unknown"}");
                await CleanupOwnedThreadsAsync(cancellationToken).ConfigureAwait(false);
            }
            catch { StopProcess(); throw; }
        }
        finally { _startGate.Release(); }
    }

    public async Task<CodexAccount?> ReadAccountAsync(bool refreshToken = false, CancellationToken cancellationToken = default)
    {
        var result = await SendRequestAsync("account/read", new { refreshToken }, cancellationToken).ConfigureAwait(false);
        if (!result.TryGetProperty("account", out var account) || account.ValueKind != JsonValueKind.Object) return null;
        return new CodexAccount(String(account, "email"), String(account, "planType"), String(account, "type") ?? "unknown");
    }

    public async Task<CodexDeviceLogin> StartDeviceLoginAsync(CancellationToken cancellationToken = default)
    {
        var result = await SendRequestAsync("account/login/start", new { type = "chatgptDeviceCode" }, cancellationToken).ConfigureAwait(false);
        return new CodexDeviceLogin(
            String(result, "loginId") ?? throw new CodexAppServerException(CodexFailureKind.Protocol, "Codex did not return a login id."),
            String(result, "verificationUrl") ?? throw new CodexAppServerException(CodexFailureKind.Protocol, "Codex did not return a verification URL."),
            String(result, "userCode") ?? throw new CodexAppServerException(CodexFailureKind.Protocol, "Codex did not return a device code."));
    }

    public async Task<CodexAccount> WaitForLoginAsync(string loginId, CancellationToken cancellationToken = default)
    {
        var completion = new TaskCompletionSource<CodexAccount>(TaskCreationOptions.RunContinuationsAsynchronously);
        Action<JsonElement>? handler = null;
        handler = message =>
        {
            if (!string.Equals(String(message, "method"), "account/login/completed", StringComparison.Ordinal)) return;
            var parameters = message.TryGetProperty("params", out var value) ? value : default;
            if (!string.Equals(String(parameters, "loginId"), loginId, StringComparison.Ordinal)) return;
            if (parameters.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.True)
                _ = CompleteAccountAsync(completion, cancellationToken);
            else completion.TrySetException(new CodexAppServerException(CodexFailureKind.SignedOut,
                String(parameters, "error") ?? "ChatGPT sign-in was not completed."));
        };
        AddNotificationHandler(handler);
        try
        {
            using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            return await completion.Task.ConfigureAwait(false);
        }
        finally { RemoveNotificationHandler(handler); }
    }

    public async Task CancelLoginAsync(string loginId, CancellationToken cancellationToken = default) =>
        _ = await SendRequestAsync("account/login/cancel", new { loginId }, cancellationToken).ConfigureAwait(false);

    public async Task LogoutAsync(CancellationToken cancellationToken = default) =>
        _ = await SendRequestAsync("account/logout", new { }, cancellationToken).ConfigureAwait(false);

    private async Task CompleteAccountAsync(TaskCompletionSource<CodexAccount> completion, CancellationToken cancellationToken)
    {
        try
        {
            completion.TrySetResult(await ReadAccountAsync(true, cancellationToken).ConfigureAwait(false)
                ?? throw new CodexAppServerException(CodexFailureKind.SignedOut, "Sign-in completed without an account."));
        }
        catch (Exception ex) { completion.TrySetException(ex); }
    }

    public async Task<IReadOnlyList<CodexModel>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var result = await SendRequestAsync("model/list", new { limit = 100, includeHidden = false }, cancellationToken).ConfigureAwait(false);
        return CodexModelCatalogParser.Parse(result);
    }

    public async Task<CodexRateLimit?> ReadRateLimitAsync(CancellationToken cancellationToken = default)
    {
        var result = await SendRequestAsync("account/rateLimits/read", new { }, cancellationToken).ConfigureAwait(false);
        var limits = result.TryGetProperty("rateLimits", out var value) ? value : default;
        if (limits.ValueKind != JsonValueKind.Object) return null;
        var primary = limits.TryGetProperty("primary", out var item) ? item : default;
        return new CodexRateLimit(String(limits, "limitId"),
            primary.TryGetProperty("usedPercent", out var used) && used.TryGetInt32(out var percent) ? percent : null,
            primary.TryGetProperty("resetsAt", out var reset) && reset.TryGetInt64(out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null);
    }

    public async IAsyncEnumerable<string> StreamTurnAsync(string model, string? reasoningEffort, string prompt, byte[]? image,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var item in StreamSearchTurnAsync(model, reasoningEffort, prompt, image is { Length: > 0 } ? [image] : [], false, cancellationToken).ConfigureAwait(false))
            if (item is DynamicIsland.Q.Core.QStreamEvent.Text text) yield return text.Value;
    }

    public async IAsyncEnumerable<DynamicIsland.Q.Core.QStreamEvent> StreamSearchTurnAsync(string model, string? reasoningEffort, string prompt, IEnumerable<byte[]> images, bool webSearch,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await StartAsync(cancellationToken).ConfigureAwait(false);
        var workspace = Path.Combine(DynamicIsland.Windows.Infrastructure.AppDataPaths.Root, "CodexWorkspace");
        Directory.CreateDirectory(workspace);
        var thread = await SendRequestAsync("thread/start",
            CodexTurnStartRequest.CreateThread(model, workspace, webSearch), cancellationToken).ConfigureAwait(false);
        var threadId = String(thread.GetProperty("thread"), "id")
            ?? throw new CodexAppServerException(CodexFailureKind.Protocol, "Codex did not return a thread id.");
        await using var resources = new CodexTurnResources(() => TryDeleteThreadAsync(threadId));
        _threadLedger.Add(threadId);
        var input = new List<object> { new { type = "text", text = prompt } };
        var index = 0;
        foreach (var image in images)
        {
            var tempImage = resources.CreateImagePath(index++);
            await File.WriteAllBytesAsync(tempImage, image, cancellationToken).ConfigureAwait(false);
            input.Add(new { type = "localImage", path = tempImage });
        }

        var channel = Channel.CreateUnbounded<DynamicIsland.Q.Core.QStreamEvent>();
        var completed = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var accumulator = new CodexTurnNotificationAccumulator(threadId);
        string? turnId = null;
        Action<JsonElement>? handler = message =>
        {
            try
            {
                var update = accumulator.Process(message);
                if (update is null) return;
                if (update.Kind == CodexTurnUpdateKind.Text && !string.IsNullOrEmpty(update.Value)) channel.Writer.TryWrite(new DynamicIsland.Q.Core.QStreamEvent.Text(update.Value));
                else if (webSearch && update.Kind is CodexTurnUpdateKind.Searching or CodexTurnUpdateKind.SearchCompleted)
                    channel.Writer.TryWrite(new DynamicIsland.Q.Core.QStreamEvent.Search(update.Kind == CodexTurnUpdateKind.Searching));
                else if (update.Kind == CodexTurnUpdateKind.Completed) { channel.Writer.TryComplete(); completed.TrySetResult(null); }
                else if (update.Kind == CodexTurnUpdateKind.Failed)
                {
                    channel.Writer.TryComplete();
                    var kind = CodexErrorClassifier.Classify(update.Value);
                    completed.TrySetResult(new CodexAppServerException(kind, CodexErrorClassifier.UserMessage(kind, update.Value)));
                }
            }
            catch (Exception ex) { channel.Writer.TryComplete(); completed.TrySetResult(ex); }
        };
        AddNotificationHandler(handler);
        using var cancellationRegistration = cancellationToken.Register(() =>
        {
            var activeTurnId = turnId;
            if (activeTurnId is not null) _ = TryInterruptAsync(threadId, activeTurnId);
        });
        try
        {
            var started = await SendRequestAsync("turn/start", CodexTurnStartRequest.Create(threadId, input, model, reasoningEffort), cancellationToken).ConfigureAwait(false);
            turnId = started.TryGetProperty("turn", out var turn) ? String(turn, "id") : null;
            while (await channel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                while (channel.Reader.TryRead(out var text)) yield return text;
            var failure = await completed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            if (failure is not null) throw failure;
            _log?.Info($"Codex turn completed: model={model}, effort={reasoningEffort ?? "auto"}, outcome=completed");
        }
        finally
        {
            if (cancellationToken.IsCancellationRequested)
                _log?.Info($"Codex turn completed: model={model}, effort={reasoningEffort ?? "auto"}, outcome=cancelled");
            RemoveNotificationHandler(handler);
        }
    }

    public async Task InterruptTurnAsync(string threadId, string turnId, CancellationToken cancellationToken = default) =>
        _ = await SendRequestAsync("turn/interrupt", new { threadId, turnId }, cancellationToken).ConfigureAwait(false);

    public async Task DeleteThreadAsync(string threadId, CancellationToken cancellationToken = default)
    {
        _ = await SendRequestAsync("thread/delete", new { threadId }, cancellationToken).ConfigureAwait(false);
        _threadLedger.Remove(threadId);
    }

    private async Task TryInterruptAsync(string threadId, string turnId)
    {
        try { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)); _ = await SendRequestAsync("turn/interrupt", new { threadId, turnId }, timeout.Token).ConfigureAwait(false); }
        catch { }
    }

    private async Task TryDeleteThreadAsync(string threadId)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            _ = await SendRequestAsync("thread/delete", new { threadId }, timeout.Token).ConfigureAwait(false);
            _threadLedger.Remove(threadId);
        }
        catch { }
    }

    private async Task CleanupOwnedThreadsAsync(CancellationToken cancellationToken)
    {
        foreach (var threadId in _threadLedger.Snapshot())
        {
            try { _ = await SendRequestCoreAsync("thread/delete", new { threadId }, cancellationToken).ConfigureAwait(false); _threadLedger.Remove(threadId); }
            catch { }
        }
    }

    private async Task<JsonElement> SendRequestAsync(string method, object parameters, CancellationToken cancellationToken)
    {
        await StartAsync(cancellationToken).ConfigureAwait(false);
        return await SendRequestCoreAsync(method, parameters, cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonElement> SendRequestCoreAsync(string method, object parameters, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _nextId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        Process owner;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            owner = _process ?? throw new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex service is not running.");
            if (method != "initialize" && !_initialized)
                throw new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex service is reconnecting. Try again.");
            _pending[id] = new PendingRequest(owner, completion);
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            await WriteAsync(JsonSerializer.Serialize(new { method, id, @params = parameters }), timeout.Token, owner).ConfigureAwait(false);
            using var registration = timeout.Token.Register(() => completion.TrySetCanceled(timeout.Token));
            var response = await completion.Task.ConfigureAwait(false);
            if (response.TryGetProperty("error", out var error)) throw CodexErrorClassifier.FromProtocol(method, error);
            return response.TryGetProperty("result", out var value) ? value : response;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CodexAppServerException(CodexFailureKind.Network, "Codex did not respond in time.", method);
        }
        finally { _pending.TryRemove(id, out _); }
    }

    private Task SendNotificationAsync(string method, object parameters, CancellationToken cancellationToken) =>
        WriteAsync(JsonSerializer.Serialize(new { method, @params = parameters }), cancellationToken);

    private async Task WriteAsync(string line, CancellationToken cancellationToken, Process? expectedProcess = null)
    {
        Process owner;
        StreamWriter writer;
        lock (_gate)
        {
            owner = _process ?? throw new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex service is not running.");
            if (expectedProcess is not null && !ReferenceEquals(owner, expectedProcess))
                throw new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex connection was replaced. Try again.");
            writer = _writer ?? throw new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex service is not running.");
        }
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_gate)
                if (!ReferenceEquals(_process, owner) || !ReferenceEquals(_writer, writer))
                    throw new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex connection was replaced. Try again.");
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally { _writeGate.Release(); }
    }

    private async Task ReadLoopAsync(Process owner, StreamReader output, StreamReader error)
    {
        _ = DrainErrorAsync(error);
        try
        {
            while (await output.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                lock (_gate) if (!ReferenceEquals(_process, owner)) return;
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement.Clone();
                if (root.TryGetProperty("method", out _) && root.TryGetProperty("id", out var serverRequestId))
                {
                    await DeclineServerRequestAsync(owner, serverRequestId, String(root, "method") ?? string.Empty).ConfigureAwait(false);
                    continue;
                }
                Action<JsonElement>? notification = null;
                lock (_gate)
                {
                    if (!ReferenceEquals(_process, owner)) return;
                    if (root.TryGetProperty("id", out var id) && id.TryGetInt32(out var requestId)
                        && _pending.TryGetValue(requestId, out var pending) && ReferenceEquals(pending.Owner, owner)
                        && _pending.TryRemove(requestId, out _)) pending.Completion.TrySetResult(root);
                    else notification = _notification;
                }
                notification?.Invoke(root);
            }
            throw new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex service stopped unexpectedly.");
        }
        catch (Exception ex)
        {
            var failure = ex as CodexAppServerException ?? new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex service stopped unexpectedly.", innerException: ex);
            FailProcessRequests(owner, failure);
        }
    }

    private static async Task DrainErrorAsync(StreamReader error)
    {
        try { while (await error.ReadLineAsync().ConfigureAwait(false) is not null) { } }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
    }

    private Task DeclineServerRequestAsync(Process owner, JsonElement id, string method)
    {
        object response = method.EndsWith("requestApproval", StringComparison.Ordinal)
            ? new { id, result = new { decision = "decline" } }
            : new { id, error = new { code = -32601, message = "Sutra Assistant does not enable tools or interactive requests." } };
        _log?.Info($"Codex server request declined: method={method}");
        return WriteAsync(JsonSerializer.Serialize(response), CancellationToken.None, owner);
    }

    internal async Task<CodexRuntimeInfo> ValidateRuntimeAsync(CodexRuntimeInfo runtime, CancellationToken cancellationToken)
    {
        if (runtime.Version is not null && CodexRuntimeVersion.TryParse(runtime.Version, out var manifestVersion))
        {
            if (!manifestVersion.IsAtLeast(CodexRuntimeResolver.MinimumSupportedVersion)) throw new CodexAppServerException(CodexFailureKind.RuntimeTooOld, CodexErrorClassifier.UserMessage(CodexFailureKind.RuntimeTooOld));
            return runtime;
        }
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = runtime.ExecutablePath, Arguments = "--version", UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            }
        };
        if (!process.Start()) throw new CodexAppServerException(CodexFailureKind.RuntimeInvalid, "Codex could not be started.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var output = await stdout.ConfigureAwait(false);
            await stderr.ConfigureAwait(false);
            if (process.ExitCode != 0) throw new CodexAppServerException(CodexFailureKind.RuntimeInvalid, "Codex could not report its version. Restart or update Codex, then retry.");
            if (!CodexRuntimeVersion.TryParseOutput(output, out var version)) throw new CodexAppServerException(CodexFailureKind.RuntimeInvalid, "The Codex version could not be verified. Update Codex, then retry.");
            if (!version.IsAtLeast(CodexRuntimeResolver.MinimumSupportedVersion)) throw new CodexAppServerException(CodexFailureKind.RuntimeTooOld, CodexErrorClassifier.UserMessage(CodexFailureKind.RuntimeTooOld));
            _log?.Debug($"Codex version verified: source={runtime.Source}, version={version.Value}");
            return runtime with { Version = version.Value, IsValidated = true };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CodexAppServerException(CodexFailureKind.RuntimeInvalid, "Codex did not respond to its version check. Restart Codex, then retry.");
        }
        finally { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { } }
    }

    private bool FailProcessRequests(Process owner, Exception failure)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_process, owner)) return false;
            _initialized = false;
            foreach (var pending in _pending.Values)
                if (ReferenceEquals(pending.Owner, owner)) pending.Completion.TrySetException(failure);
            return true;
        }
    }

    private void OnProcessExited(Process owner)
    {
        var failure = new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex service stopped unexpectedly.");
        if (FailProcessRequests(owner, failure)) _log?.Error("Codex service exited: category=ServerExited");
    }

    private void AddNotificationHandler(Action<JsonElement> handler) { lock (_gate) _notification += handler; }
    private void RemoveNotificationHandler(Action<JsonElement> handler) { lock (_gate) _notification -= handler; }
    private static string? String(JsonElement value, string property) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(property, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    private void StopProcess()
    {
        Process? process;
        lock (_gate)
        {
            process = _process;
            if (process is not null)
                FailProcessRequests(process, new CodexAppServerException(CodexFailureKind.ServerExited, "The Codex connection was closed."));
            _process = null; _writer = null; _initialized = false;
        }
        if (process is not null) try { if (!process.HasExited) process.Kill(true); } catch { }
        process?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        StopProcess();
        if (_readerTask is not null) try { await _readerTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { }
        // In-flight calls can still unwind their finally blocks after the pipe is
        // closed. These async-only managed gates are collected with the client;
        // disposing them here can make a pending Release throw during shutdown.
    }
}
