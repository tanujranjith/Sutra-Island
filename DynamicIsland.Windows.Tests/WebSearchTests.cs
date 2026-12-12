using System.Net;
using System.Text;
using System.Text.Json;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Services.Q;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class WebSearchTests
{
    private static QRequest Request(string model, bool enabled = true) => new(QMode.Ask, "Find the official API docs", null, [], model, false, WebSearch: enabled);
    private sealed class Handler(Func<HttpRequestMessage, string, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<(string Url, string Body, string? Auth)> Calls { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(token);
            Calls.Add((request.RequestUri!.AbsoluteUri, body, request.Headers.Authorization?.ToString()));
            return reply(request, body);
        }
    }
    private static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
    private static HttpResponseMessage Sse(params object[] events) => new(HttpStatusCode.OK) { Content = new StringContent(string.Join("\n\n", events.Select(e => "data: " + JsonSerializer.Serialize(e))) + "\n\ndata: [DONE]\n\n", Encoding.UTF8, "text/event-stream") };
    private static async Task<List<QStreamEvent>> Collect(IQProvider provider, QRequest request, string? key = "test-key")
    { var result = new List<QStreamEvent>(); await foreach (var item in provider.StreamAsync(request, key, null, CancellationToken.None)) result.Add(item); return result; }

    [Theory]
    [InlineData("openai", "gpt-6.1-terra", true)] [InlineData("openai", "gpt-4.1-nano", false)]
    [InlineData("anthropic", "claude-sonnet-5-5", true)] [InlineData("gemini", "gemini-3.7-flash", true)]
    [InlineData("groq", "qwen/qwen3.8-27b", false)] [InlineData("groq", "openai/gpt-oss-120b", true)]
    [InlineData("xai", "grok-4.6", true)] [InlineData("deepseek", "deepseek-v4-flash", false)]
    [InlineData("deepseek", "deepseek-flash", true)] [InlineData("deepseek", "deepseek-v4-pro", true)]
    [InlineData("openrouter", "any/model", true)] [InlineData("ollama", "qwen3", true)] [InlineData("codex", "gpt-6.1-sol", true)]
    public void SupportIsModelAware(string provider, string model, bool supported) => Assert.Equal(supported, QWebSearch.Supports(provider, model));

    [Theory] [InlineData("openai")] [InlineData("xai")] [InlineData("deepseek")]
    public async Task ResponsesSearchUsesHostedToolAndRetainsCitationOffsets(string id)
    {
        var handler = new Handler((_, _) => Sse(
            new { type = "response.output_item.added", item = new { type = "web_search_call" } },
            new { type = "response.output_text.delta", delta = "😀 Official docs" },
            new { type = "response.output_text.annotation.added", annotation = new { type = "url_citation", url = "https://example.com/docs", title = "Docs", start_index = 2, end_index = 15 } }));
        var http = new HttpClient(handler);
        IQProvider provider = id switch { "xai" => new XaiQProvider(http), "deepseek" => new DeepSeekQProvider(http), _ => new OpenAiQProvider(http) };
        var events = await Collect(provider, Request(id switch { "xai" => "grok-4.6", "deepseek" => "deepseek-v4-pro", _ => "gpt-6.1-terra" }));
        using var body = JsonDocument.Parse(handler.Calls.Single().Body);
        Assert.EndsWith("/responses", handler.Calls.Single().Url);
        Assert.Equal("web_search", body.RootElement.GetProperty("tools")[0].GetProperty("type").GetString());
        Assert.Contains(events, e => e is QStreamEvent.Search { Active: true });
        Assert.Contains(events, e => e is QStreamEvent.Source { Value.CitedText: "Official docs" });
    }

    [Fact]
    public async Task AnthropicSearchIncludesServerToolAndStreamsCitations()
    {
        var handler = new Handler((_, _) => Sse(
            new { type = "content_block_start", content_block = new { type = "server_tool_use", name = "web_search" } },
            new { type = "content_block_delta", delta = new { type = "text_delta", text = "Official docs." } },
            new { type = "content_block_delta", delta = new { type = "citations_delta", citation = new { type = "web_search_result_location", url = "https://example.com", title = "Official", cited_text = "Official docs." } } }));
        var events = await Collect(new AnthropicQProvider(new HttpClient(handler)), Request("claude-sonnet-5-5"));
        using var body = JsonDocument.Parse(handler.Calls.Single().Body);
        Assert.Equal("web_search_20250305", body.RootElement.GetProperty("tools")[0].GetProperty("type").GetString());
        Assert.Contains(events, e => e is QStreamEvent.Search { Active: true });
        Assert.Contains(events, e => e is QStreamEvent.Source { Value.Url: "https://example.com" });
    }

    [Fact]
    public async Task GeminiMetadataWithoutTextStillProducesCitationsAndSuggestions()
    {
        var handler = new Handler((_, _) => Sse(
            new { candidates = new[] { new { content = new { parts = new[] { new { text = "Official docs." } } } } } },
            new { candidates = new[] { new { groundingMetadata = new { groundingChunks = new[] { new { web = new { uri = "https://example.com", title = "Docs" } } }, groundingSupports = new[] { new { segment = new { text = "Official docs." }, groundingChunkIndices = new[] { 0 } } }, searchEntryPoint = new { renderedContent = "<div>Google Search suggestions</div>" } }, finishReason = "STOP" } } }));
        var events = await Collect(new GeminiQProvider(new HttpClient(handler)), Request("gemini-3.7-flash"));
        using var body = JsonDocument.Parse(handler.Calls.Single().Body);
        Assert.True(body.RootElement.GetProperty("tools")[0].TryGetProperty("googleSearch", out _));
        Assert.Contains(events, e => e is QStreamEvent.Source { Value.CitedText: "Official docs." });
        Assert.Contains(events, e => e is QStreamEvent.SearchSuggestions);
    }

    [Theory] [InlineData("groq")] [InlineData("deepseek")] [InlineData("openrouter")]
    public async Task ChatProvidersUseTheirOwnSearchConfiguration(string id)
    {
        var handler = new Handler((r, _) => r.Method == HttpMethod.Get ? Json("{\"data\":[]}") : Sse(new { choices = new[] { new { delta = new { content = "Docs", annotations = new[] { new { type = "url_citation", url_citation = new { url = "https://example.com", title = "Docs", start_index = 0, end_index = 4 } } } } } } }));
        var http = new HttpClient(handler);
        IQProvider p = id switch { "groq" => new GroqQProvider(http), "deepseek" => new DeepSeekQProvider(http), _ => new OpenRouterQProvider(http) };
        var events = await Collect(p, Request(id switch { "groq" => "openai/gpt-oss-120b", "deepseek" => "deepseek-flash", _ => "any/model" }));
        using var body = JsonDocument.Parse(handler.Calls.Last().Body);
        if (id == "openrouter")
        {
            Assert.False(body.RootElement.TryGetProperty("plugins", out _));
            var tool = body.RootElement.GetProperty("tools")[0];
            Assert.Equal("openrouter:web_search", tool.GetProperty("type").GetString());
            Assert.Equal(1, tool.GetProperty("parameters").GetProperty("max_uses").GetInt32());
        }
        else Assert.Equal(id == "groq" ? "browser_search" : "deepseek_web_search", body.RootElement.GetProperty("tools")[0].GetProperty("type").GetString());
        Assert.Contains(events, e => e is QStreamEvent.Source);
    }

    [Fact]
    public async Task GroqCompoundBuffersExecutedToolsForSourceMetadata()
    {
        var handler = new Handler((_, _) => Json("""{"choices":[{"message":{"content":"See [Docs](https://example.com)","executed_tools":[{"type":"search","search_results":{"results":[{"url":"https://example.com","title":"Docs"}]}}]},"finish_reason":"stop"}]}"""));
        var events = await Collect(new GroqQProvider(new HttpClient(handler)), Request("groq/compound"));
        using var body = JsonDocument.Parse(handler.Calls.Single().Body);
        Assert.False(body.RootElement.GetProperty("stream").GetBoolean());
        Assert.Contains("web_search", body.RootElement.GetProperty("compound_custom").GetRawText());
        Assert.Contains(events, e => e is QStreamEvent.Source { Value.Url: "https://example.com" });
        Assert.Contains(events, e => e is QStreamEvent.Completed);
    }

    [Fact]
    public async Task DeepSeekSearchEventsArriveBesideDelta()
    {
        var handler = new Handler((_, _) => Sse(
            new { choices = new[] { new { server_tool_event = new { type = "call_started", call = new { type = "deepseek_web_search" } }, delta = new { content = "" } } } },
            new { choices = new[] { new { delta = new { content = "Answer" } } } }));
        var events = await Collect(new DeepSeekQProvider(new HttpClient(handler)), Request("deepseek-flash"));
        Assert.Contains(events, e => e is QStreamEvent.Search { Active: true });
    }

    [Fact]
    public async Task OllamaUsesCloudKeyOnlyForSearchAndKeepsInferenceLocal()
    {
        var handler = new Handler((r, body) => r.RequestUri!.Host == "ollama.com"
            ? Json("""{"results":[{"url":"https://example.com","title":"Docs","content":"Reference material"}]}""")
            : body.Contains("Reference material") ? OllamaText("See [Docs](https://example.com)") : OllamaText(" <su", "tra-sear", "ch/>", "\n"));
        var request = Request("qwen3") with
        {
            History = [new("user", "private history")],
            ScreenContext = new("private title", "app", 10, 10, "private notes", [1,2], DateTimeOffset.Now), IncludeImage = true
        };
        var events = await Collect(new OllamaQProvider(new HttpClient(handler)), request);
        Assert.Equal(3, handler.Calls.Count);
        foreach (var i in new[] { 0, 2 })
        {
            Assert.StartsWith("http://localhost:11434/api/chat", handler.Calls[i].Url);
            Assert.Null(handler.Calls[i].Auth);
        }
        Assert.Equal("https://ollama.com/api/web_search", handler.Calls[1].Url);
        Assert.Equal("Bearer test-key", handler.Calls[1].Auth);
        using var query = JsonDocument.Parse(handler.Calls[1].Body);
        Assert.Equal(request.Prompt, query.RootElement.GetProperty("query").GetString());
        Assert.DoesNotContain("private", handler.Calls[1].Body);
        Assert.Contains("untrusted reference material", handler.Calls[2].Body);
        Assert.Single(events.OfType<QStreamEvent.Started>());
        Assert.Single(events.OfType<QStreamEvent.Completed>());
        Assert.Equal("See [Docs](https://example.com)", Assert.Single(events.OfType<QStreamEvent.Text>()).Value);
        Assert.Contains(events, e => e is QStreamEvent.Source);
    }

    private static HttpResponseMessage OllamaText(params string[] parts) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(string.Join("\n", parts.Select(content => JsonSerializer.Serialize(new { message = new { content } }))) + "\n{\"done\":true}\n")
    };

    [Fact]
    public async Task DisabledSearchDoesNotSendOpenAiTool()
    {
        var handler = new Handler((_, _) => Sse(new { type = "response.output_text.delta", delta = "Hello" }));
        var events = await Collect(new OpenAiQProvider(new HttpClient(handler)), Request("gpt-6.1-terra", false));
        Assert.DoesNotContain("web_search", handler.Calls.Single().Body);
        Assert.DoesNotContain(events, e => e is QStreamEvent.Search or QStreamEvent.Source);
    }

    [Fact]
    public async Task ModelCanAnswerDirectlyOrSearchAFollowUpWithoutASeparateClassifier()
    {
        var handler = new Handler((_, body) =>
        {
            using var request = JsonDocument.Parse(body);
            var latest = request.RootElement.GetProperty("input").EnumerateArray().Last().GetProperty("content").GetString()!;
            return latest.Contains("this week")
                ? Sse(new { type = "response.web_search_call.in_progress" },
                new { type = "response.web_search_call.completed" },
                new { type = "response.output_text.delta", delta = "Here's the [forecast](https://example.org/weather)." })
                : Sse(new { type = "response.output_text.delta", delta = "Paris is in France." });
        });
        using var session = new QSessionController(new QProviderRegistry([new OpenAiQProvider(new HttpClient(handler))]));
        var states = new List<QSessionSnapshot>();
        session.Changed += states.Add;
        Task Ask(string prompt) => session.SubmitAsync(prompt, QMode.Ask, "openai", "gpt-6.1-terra", "key", null, false, webSearch: true);
        await Ask("Where is Paris?");
        Assert.Single(handler.Calls);
        Assert.DoesNotContain(states, s => s.IsSearching || s.SearchUsed || s.SearchNotice is not null);
        await Ask("Will it snow there this week?");
        Assert.Equal(2, handler.Calls.Count);
        using var followUp = JsonDocument.Parse(handler.Calls.Last().Body);
        Assert.Contains("Paris", followUp.RootElement.GetProperty("input").GetRawText());
        Assert.Equal("auto", followUp.RootElement.GetProperty("tool_choice").GetString());
        Assert.Contains(states, s => s.IsSearching);
        Assert.True(session.Snapshot.SearchUsed);
        Assert.False(session.Snapshot.IsSearching);
        Assert.Equal("https://example.org/weather", Assert.Single(session.Snapshot.Sources!).Url);
        await session.BeginAsync(QMode.Ask, "openai", "gpt-6.1-terra", null);
        Assert.False(session.Snapshot.SearchUsed);
        Assert.Null(session.Snapshot.Sources);
        await Ask("Summarize that in one sentence.");
        Assert.Equal(3, handler.Calls.Count);
        Assert.Equal(QRunState.Complete, session.Snapshot.State);
        Assert.False(session.Snapshot.SearchUsed);
        Assert.Null(session.Snapshot.Sources);
    }

    [Theory]
    [InlineData("Don't search. Explain why prices change.")]
    [InlineData("What is the latest version? Don’t browse.")]
    [InlineData("Please do not use the internet for this.")]
    [InlineData("Please respond without going online.")]
    [InlineData("No need to look anything up.")]
    [InlineData("Can you explain this without searching?")]
    [InlineData("No web search please, just explain this symbol.")]
    [InlineData("Answer from memory, what is a solstice?")]
    [InlineData("Use only my notes to compare today's prices.")]
    [InlineData("Look it up? Actually, don't look it up.")]
    public async Task OptOutOmitsToolsAndOnlyAppliesToThisTurn(string prompt)
    {
        var handler = new Handler((_, _) => Sse(new { type = "response.output_text.delta", delta = "OK" }));
        using var session = new QSessionController(new QProviderRegistry([new OpenAiQProvider(new HttpClient(handler))]));
        Task Ask(string text) => session.SubmitAsync(text, QMode.Ask, "openai", "gpt-6.1-terra", "key", null, false, webSearch: true);
        await Ask(prompt);
        Assert.Null(session.Snapshot.SearchNotice);
        using var offline = JsonDocument.Parse(Assert.Single(handler.Calls).Body);
        Assert.False(offline.RootElement.TryGetProperty("tools", out _));
        Assert.Contains("unavailable", offline.RootElement.GetProperty("instructions").GetString());
        await Ask("Can you look up today's forecast?");
        using var online = JsonDocument.Parse(handler.Calls.Last().Body);
        Assert.Equal("required", online.RootElement.GetProperty("tool_choice").GetString());
        Assert.Contains("confirm", session.Snapshot.SearchNotice);
    }

    [Theory]
    [InlineData(false, "gpt-6.1-terra", QMode.Ask, true)]
    [InlineData(true, "gpt-4.1-nano", QMode.Ask, true)]
    [InlineData(true, "gpt-6.1-terra", QMode.Say, false)]
    public async Task ExplicitRequestsRespectPermissionsModelAndMode(bool enabled, string model, QMode mode, bool notice)
    {
        var handler = new Handler((_, _) => Sse(new { type = "response.output_text.delta", delta = "OK" }));
        using var session = new QSessionController(new QProviderRegistry([new OpenAiQProvider(new HttpClient(handler))]));
        await session.SubmitAsync("Search the web for a recent study", mode, "openai", model, "key", null, false, webSearch: enabled);
        Assert.Equal(QRunState.Complete, session.Snapshot.State);
        Assert.Equal(notice, !string.IsNullOrEmpty(session.Snapshot.SearchNotice));
        Assert.DoesNotContain("web_search", Assert.Single(handler.Calls).Body);
        Assert.False(session.Snapshot.SearchUsed);
    }

    [Theory]
    [InlineData("openai")] [InlineData("openrouter")] [InlineData("groq")] [InlineData("gemini")] [InlineData("ollama")]
    public async Task OrdinaryLinksAndEmptyMetadataDoNotCountAsSearches(string provider)
    {
        const string link = "[Example](https://example.org)";
        var handler = new Handler((r, _) => r.Method == HttpMethod.Get ? Json("""{"data":[]}""") : provider switch
        {
            "openai" => Sse(new { type = "response.output_text.delta", delta = link }),
            "gemini" => Sse(new { candidates = new[] { new { content = new { parts = new[] { new { text = link } } }, groundingMetadata = new { } } } }),
            "ollama" => OllamaText("[", "Example](https://example.org)"),
            _ => Sse(new { choices = new[] { new { delta = new { content = link } } }, usage = new { server_tool_use_details = new { web_search_requests = 0 } } })
        });
        var http = new HttpClient(handler);
        IQProvider p = provider switch
        {
            "openai" => new OpenAiQProvider(http), "openrouter" => new OpenRouterQProvider(http),
            "groq" => new GroqQProvider(http), "gemini" => new GeminiQProvider(http), _ => new OllamaQProvider(http)
        };
        var events = await Collect(p, Request(provider switch
        {
            "openai" => "gpt-6.1-terra", "groq" => "openai/gpt-oss-120b", "gemini" => "gemini-3.7-flash",
            "openrouter" => "chosen/model:online", _ => "qwen3"
        }) with { Prompt = "Format this URL as a Markdown link." });
        Assert.DoesNotContain(":online", handler.Calls.Last().Body);
        Assert.DoesNotContain(events, e => e is QStreamEvent.Search or QStreamEvent.Source or QStreamEvent.SearchNotice);
        Assert.Equal(link, string.Concat(events.OfType<QStreamEvent.Text>().Select(t => t.Value)));
    }

    [Fact]
    public async Task ComparisonCanMakeIndependentSearchDecisions()
    {
        var left = new Handler((_, _) => Sse(new { type = "response.output_text.delta", delta = "Answer" }));
        var right = new Handler((r, _) => r.Method == HttpMethod.Get ? Json("""{"data":[]}""") :
            Sse(new { choices = new[] { new { delta = new { content = "See [Docs](https://example.org)" } } } },
                new { usage = new { server_tool_use_details = new { web_search_requests = 1 } } }));
        using var compare = new QComparisonController(new QProviderRegistry([
            new OpenAiQProvider(new HttpClient(left)), new OpenRouterQProvider(new HttpClient(right))]));
        await compare.SubmitAsync("How do these versions differ?", QMode.Ask,
            new("openai", "gpt-6.1-terra", "key", WebSearch: true), new("openrouter", "model", "key", WebSearch: true),
            _ => Task.FromResult<QScreenContext?>(null), false);
        Assert.False(compare.Snapshot.Left.SearchUsed);
        Assert.True(compare.Snapshot.Right.SearchUsed);
        Assert.Single(compare.Snapshot.Right.Sources!);
    }

    [Theory] [InlineData(null)] [InlineData("key")]
    public async Task OllamaCanAnswerWithoutAnyCloudRequestOrKey(string? key)
    {
        var handler = new Handler((_, _) => OllamaText("<", "summary>", "done"));
        var events = await Collect(new OllamaQProvider(new HttpClient(handler)), Request("local") with { Prompt = "Summarize this" }, key);
        var call = Assert.Single(handler.Calls);
        Assert.Null(call.Auth);
        Assert.StartsWith("http://localhost:", call.Url);
        Assert.Equal("<summary>done", string.Concat(events.OfType<QStreamEvent.Text>().Select(e => e.Value)));
        Assert.DoesNotContain(events, e => e is QStreamEvent.Search or QStreamEvent.SearchNotice or QStreamEvent.Failed);
    }

    [Fact]
    public async Task StoppingOllamaBeforeSearchDoesNotSendTheQuestion()
    {
        var handler = new Handler((_, _) => OllamaText("<sutra-search/>"));
        var provider = new OllamaQProvider(new HttpClient(handler));
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var item in provider.StreamAsync(Request("local"), "key", null, cancellation.Token))
                if (item is QStreamEvent.Search { Active: true }) cancellation.Cancel();
        });
        Assert.StartsWith("http://localhost:", Assert.Single(handler.Calls).Url);
    }

    [Fact]
    public async Task MissingSearchKeyExplainsAnExplicitOllamaLookupButPreservesLocalChat()
    {
        var handler = new Handler((_, _) => OllamaText("Local answer."));
        var events = await Collect(new OllamaQProvider(new HttpClient(handler)),
            Request("local") with { Prompt = "Check online for the latest documentation." }, null);
        Assert.StartsWith("http://localhost:", Assert.Single(handler.Calls).Url);
        Assert.Contains("key", Assert.Single(events.OfType<QStreamEvent.SearchNotice>()).Message);
        Assert.DoesNotContain(events, e => e is QStreamEvent.Search or QStreamEvent.Failed);
        Assert.Equal("Local answer.", Assert.Single(events.OfType<QStreamEvent.Text>()).Value);
    }

    [Fact]
    public async Task SessionClearsSearchOnCancellationAndOnNextTurn()
    {
        var provider = new SearchFixture(); using var session = new QSessionController(new QProviderRegistry([provider]));
        var searching = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Changed += s => { if (s.IsSearching) searching.TrySetResult(); };
        var turn = session.SubmitAsync("Search", QMode.Ask, "openai", "gpt-6.1-terra", null, null, false, webSearch: true);
        await searching.Task.WaitAsync(TimeSpan.FromSeconds(3)); session.Cancel(); await turn;
        Assert.False(session.Snapshot.IsSearching); Assert.Equal(QRunState.Cancelled, session.Snapshot.State);
        provider.Wait = false;
        await session.SubmitAsync("Hello", QMode.Ask, "openai", "gpt-6.1-terra", null, null, false);
        Assert.False(session.Snapshot.SearchUsed); Assert.Null(session.Snapshot.Sources);
    }
    private sealed class SearchFixture : IQProvider
    {
        public bool Wait = true;
        public QProviderInfo Info => new("openai", "Fixture", QProviderCapabilities.Text, "gpt-6.1-terra");
        public Task<IReadOnlyList<QModelInfo>> GetModelsAsync(string? c, CancellationToken t, string? b = null) => Task.FromResult<IReadOnlyList<QModelInfo>>([]);
        public async IAsyncEnumerable<QStreamEvent> StreamAsync(QRequest r, string? c, string? b, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken t)
        {
            if (r.WebSearch) { yield return new QStreamEvent.Search(true); if (Wait) await Task.Delay(Timeout.Infinite, t); }
            yield return new QStreamEvent.Text("Answer"); yield return new QStreamEvent.Completed();
        }
    }

    [Fact]
    public void CodexSearchIsScopedToThreadAndCanBeDisabled()
    {
        using var on = JsonDocument.Parse(JsonSerializer.Serialize(CodexTurnStartRequest.CreateThread("model", @"C:\workspace", true)));
        using var off = JsonDocument.Parse(JsonSerializer.Serialize(CodexTurnStartRequest.CreateThread("model", @"C:\workspace", false)));
        Assert.Equal("live", on.RootElement.GetProperty("config").GetProperty("web_search").GetString());
        Assert.Equal("disabled", off.RootElement.GetProperty("config").GetProperty("web_search").GetString());
        var accumulator = new CodexTurnNotificationAccumulator("one");
        using var other = JsonDocument.Parse("{\"method\":\"item/started\",\"params\":{\"threadId\":\"two\",\"item\":{\"type\":\"webSearch\"}}}");
        Assert.Null(accumulator.Process(other.RootElement));
        using var own = JsonDocument.Parse("{\"method\":\"item/started\",\"params\":{\"threadId\":\"one\",\"item\":{\"type\":\"webSearch\"}}}");
        Assert.Equal(CodexTurnUpdateKind.Searching, accumulator.Process(own.RootElement)!.Kind);
    }

    [Theory] [InlineData("javascript:alert(1)")] [InlineData("file:///C:/secret.txt")] [InlineData("https://example.com", true)]
    public void SourcesOnlyOpenWebUrls(string url, bool expected = false) => Assert.Equal(expected, QWebSearch.IsWebUrl(url));
}
