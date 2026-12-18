namespace DynamicIsland.Windows.Services.Q;

// Starts immediately after thread/start so failures while preparing an image are
// covered by the same cleanup as a completed or interrupted turn.
internal sealed class CodexTurnResources(Func<Task> releaseThread, string? temporaryDirectory = null) : IAsyncDisposable
{
    private readonly Dictionary<int, string> _imagePaths = [];
    private bool _disposed;

    public string CreateImagePath(int index = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_imagePaths.TryGetValue(index, out var path)) return path;
        return _imagePaths[index] = Path.Combine(temporaryDirectory ?? Path.GetTempPath(), $"dynamic-island-codex-{Guid.NewGuid():N}.png");
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var path in _imagePaths.Values) try { File.Delete(path); } catch { }
        await releaseThread().ConfigureAwait(false);
    }
}
