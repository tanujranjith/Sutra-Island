namespace DynamicIsland.Q.Core;

// Both selectors use this catalog on the UI dispatcher. Only model IDs and
// status are cached. Credentials are read when a request actually starts.
public sealed class QModelCatalog(IQProviderRegistry providers, Func<string, string?> getKey)
{
    private sealed class Entry
    {
        public string[] Models = [];
        public string Status = "Not tested";
        public DateTimeOffset Expires;
        public Task? Pending;
        public CancellationTokenSource? Request;
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    public event Action<string>? Changed;

    public string Status(string id) => _entries.GetValueOrDefault(id)?.Status ?? "Not tested";

    public IReadOnlyList<string> Options(string id, string current)
    {
        if (!_entries.TryGetValue(id, out var entry) || entry.Models.Length == 0)
            return QProviderPolicy.ModelSuggestions(id, current);

        // Keep custom IDs selectable even when the provider omits them.
        if (string.IsNullOrWhiteSpace(current) || entry.Models.Contains(current, StringComparer.OrdinalIgnoreCase))
            return entry.Models;
        return [current, .. entry.Models];
    }

    public void Invalidate(string id)
    {
        if (_entries.Remove(id, out var entry)) entry.Request?.Cancel();
        Changed?.Invoke(id);
    }

    public Task RefreshAsync(string id, string ollamaUrl, bool force = false)
    {
        var provider = providers.Find(id);
        if (provider is null || !provider.Info.Capabilities.HasFlag(QProviderCapabilities.ModelDiscovery))
            return Task.CompletedTask;

        if (!_entries.TryGetValue(id, out var entry)) _entries[id] = entry = new Entry();
        if (entry.Pending is { IsCompleted: false }) return entry.Pending;
        if (!force && entry.Expires > DateTimeOffset.UtcNow) return Task.CompletedTask;
        entry.Status = "Loading models…";
        var pending = entry.Pending = LoadAsync(provider, entry, ollamaUrl);
        Changed?.Invoke(id);
        return pending;
    }

    private async Task LoadAsync(IQProvider provider, Entry entry, string ollamaUrl)
    {
        var id = provider.Info.Id;
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        entry.Request = request;
        // Publish Pending before even a synchronous provider can finish.
        await Task.Yield();
        try
        {
            request.Token.ThrowIfCancellationRequested();
            var local = id.Equals("ollama", StringComparison.OrdinalIgnoreCase);
            var key = local ? null : getKey(id);
            if (!local && string.IsNullOrWhiteSpace(key))
            {
                entry.Models = [];
                entry.Status = "Add an API key to load models.";
                return;
            }

            var models = await provider.GetModelsAsync(key, request.Token, local ? ollamaUrl : null);
            request.Token.ThrowIfCancellationRequested();
            entry.Models = models.Select(model => model.Id).Where(model => !string.IsNullOrWhiteSpace(model))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var count = entry.Models.Length;
            entry.Status = count == 0 ? "No models returned. Showing suggestions."
                : $"Connected · {count} model{(count == 1 ? "" : "s")} available";
            entry.Expires = DateTimeOffset.UtcNow.AddMinutes(10);
        }
        catch (Exception ex)
        {
            var reason = ex is OperationCanceledException ? "Model lookup timed out."
                : ex is HttpRequestException { StatusCode: { } code } ? $"Model lookup failed (HTTP {(int)code})."
                : "Couldn’t load models.";
            entry.Status = reason + (entry.Models.Length == 0 ? " Showing suggestions." : " Using cached models.");
        }
        finally
        {
            entry.Pending = null;
            entry.Request = null;
            if (_entries.GetValueOrDefault(id) == entry) Changed?.Invoke(id);
        }
    }
}
