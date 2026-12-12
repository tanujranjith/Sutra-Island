using System.Security.Cryptography;

namespace DynamicIsland.Windows.Services.Flow;

/// <summary>Keep one speech model transfer active and remember the latest language change.</summary>
internal sealed class SpeechModelDownloads(Func<string, Task> download, Action settled)
{
    private readonly Lock _gate = new();
    private Task _work = Task.CompletedTask;
    private string? _active;
    private string? _pending;

    internal Task CurrentWork { get { lock (_gate) return _work; } }
    internal string? ActivePath { get { lock (_gate) return _active; } }
    internal bool IsQueued(string path) { lock (_gate) return _pending == path; }

    internal Task RequestAsync(string path)
    {
        lock (_gate)
        {
            if (_active is null)
            {
                _active = path;
                _work = Task.Run(() => RunAsync(path));
            }
            else
            {
                // A change back to the model already in flight supersedes any queued request.
                _pending = path == _active ? null : path;
            }
            return _work;
        }
    }

    internal void ClearPending()
    {
        lock (_gate) _pending = null;
    }

    // ResponseHeadersRead finishes before the model body arrives. Bound an idle read,
    // not the entire transfer, so slower connections can keep making progress.
    internal static async Task<(long Length, byte[] Digest)> CopyAndHashAsync(
        Stream input, Stream output, long sizeLimit, TimeSpan idleTimeout,
        Action<long> progress, CancellationToken shutdown)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 16];
        long length = 0;
        var lastReport = Environment.TickCount64;
        while (true)
        {
            idle.CancelAfter(idleTimeout);
            var count = await input.ReadAsync(buffer.AsMemory(), idle.Token).ConfigureAwait(false);
            idle.CancelAfter(Timeout.InfiniteTimeSpan);
            if (count == 0) break;
            length += count;
            if (length > sizeLimit) throw new IOException("the model download exceeded the size limit");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), shutdown).ConfigureAwait(false);
            var now = Environment.TickCount64;
            if (now - lastReport < 250) continue;
            lastReport = now;
            progress(length);
        }
        shutdown.ThrowIfCancellationRequested();
        return (length, hash.GetHashAndReset());
    }

    private async Task RunAsync(string path)
    {
        try
        {
            while (true)
            {
                await download(path).ConfigureAwait(false);
                lock (_gate)
                {
                    _active = _pending;
                    _pending = null;
                    if (_active is null) return;
                    path = _active;
                }
            }
        }
        catch
        {
            lock (_gate) _active = _pending = null;
            throw;
        }
        finally
        {
            // UI consumers must see the settled state during this notification.
            settled();
        }
    }
}
