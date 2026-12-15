using DynamicIsland.Q.Core;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class QModelCatalogTests
{
    private sealed class Provider(string id) : IQProvider
    {
        public QProviderInfo Info { get; } = new(id, id, QProviderCapabilities.ModelDiscovery, "default");
        public readonly List<(string? Key, string? Url, CancellationToken Token)> Calls = [];
        public TaskCompletionSource<IReadOnlyList<QModelInfo>> Result = new();
        public TaskCompletionSource Started = new();
        public Task<IReadOnlyList<QModelInfo>> GetModelsAsync(string? credential, CancellationToken token, string? baseUrl = null)
        {
            Calls.Add((credential, baseUrl, token));
            var task = Result.Task;
            Started.TrySetResult();
            return task;
        }
        public IAsyncEnumerable<QStreamEvent> StreamAsync(QRequest request, string? credential, string? baseUrl, CancellationToken token)
            => throw new NotSupportedException();
    }

    private static QModelInfo Model(string id) => new(id, id, QProviderCapabilities.Text);

    [Fact]
    public async Task SharesPendingAndCachedResultsAndPreservesCustomSelection()
    {
        var provider = new Provider("openai");
        var catalog = new QModelCatalog(new QProviderRegistry([provider]), _ => "key");
        var first = catalog.RefreshAsync("openai", "");
        Assert.Same(first, catalog.RefreshAsync("openai", ""));
        provider.Result.SetResult([Model("live"), Model("live"), Model("other")]);
        await first;
        await catalog.RefreshAsync("openai", "");
        Assert.Single(provider.Calls);
        Assert.Equal(new[] { "custom", "live", "other" }, catalog.Options("openai", "custom"));
        provider.Result = new();
        provider.Result.SetException(new HttpRequestException("secret"));
        await catalog.RefreshAsync("openai", "", force: true);
        Assert.Equal(2, provider.Calls.Count);
        Assert.DoesNotContain("secret", catalog.Status("openai"));
        Assert.Equal(new[] { "live", "other" }, catalog.Options("openai", "live"));
    }

    [Fact]
    public async Task LateResponseCannotRestoreOldKeysModels()
    {
        var provider = new Provider("openai");
        var key = "old";
        var catalog = new QModelCatalog(new QProviderRegistry([provider]), _ => key);
        var old = provider.Result;
        var first = catalog.RefreshAsync("openai", "");
        await provider.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        key = "new";
        catalog.Invalidate("openai");
        Assert.True(provider.Calls.Single().Token.IsCancellationRequested);
        provider.Result = new();
        provider.Result.SetResult([Model("new-model")]);
        await catalog.RefreshAsync("openai", "");
        Assert.Equal(key, provider.Calls.Last().Key);
        old.SetResult([Model("old-model")]);
        await first;
        Assert.Equal("new-model", Assert.Single(catalog.Options("openai", "")));
        key = "";
        catalog.Invalidate("openai");
        await catalog.RefreshAsync("openai", "");
        Assert.DoesNotContain("new-model", catalog.Options("openai", ""));
        Assert.Equal(2, provider.Calls.Count);
    }

    [Fact]
    public async Task LocalModelsStaySeparateAndEmptyResponsesUseSuggestions()
    {
        var local = new Provider("ollama");
        var cloud = new Provider("openai");
        var catalog = new QModelCatalog(new QProviderRegistry([local, cloud]), _ => "cloud-key");
        local.Result.SetResult([Model("offline")]);
        cloud.Result.SetResult([]);
        await catalog.RefreshAsync("ollama", "http://localhost:11434");
        await catalog.RefreshAsync("openai", "http://localhost:11434");
        Assert.Null(local.Calls.Single().Key);
        Assert.Equal("http://localhost:11434", local.Calls.Single().Url);
        Assert.Null(cloud.Calls.Single().Url);
        Assert.Contains("suggestions", catalog.Status("openai"));
        Assert.DoesNotContain("offline", catalog.Options("openai", ""));
        Assert.Equal("offline", Assert.Single(catalog.Options("ollama", "")));
    }
}
