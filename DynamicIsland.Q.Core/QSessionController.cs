namespace DynamicIsland.Q.Core;

public sealed class QSessionController(IQProviderRegistry providers) : IQSessionController
{
    private readonly object _gate = new();
    private CancellationTokenSource? _activeCts;
    private long _generation;
    private long _actionSequence;
    private readonly List<QMessage> _history = [];
    private IAssistantControls? _controls;
    public void AttachControls(IAssistantControls controls) => _controls = controls;
    private QSessionSnapshot _snapshot = new(QRunState.Idle, QMode.Ask, string.Empty, string.Empty, "Ready", null, null, "", "");

    public QSessionSnapshot Snapshot { get { lock (_gate) return _snapshot; } }
    public event Action<QSessionSnapshot>? Changed;

    public Task BeginAsync(QMode mode, string providerId, string model, QScreenContext? context, CancellationToken cancellationToken = default)
    {
        Cancel();
        Publish(_snapshot with
        {
            State = QRunState.Ready,
            Mode = mode,
            Prompt = string.Empty,
            Response = string.Empty,
            Status = context is null ? "Ready for a question" : $"Reading {context.WindowTitle}",
            Error = null,
            Context = context,
            ProviderId = providerId,
            Model = model,
            Action = null, EarlierActions = null,
            IsSearching = false, SearchUsed = false, Sources = null, SearchNotice = null, SearchSuggestionsHtml = null
        });
        return Task.CompletedTask;
    }

    public async Task SubmitAsync(string prompt, QMode mode, string providerId, string model, string? credential, string? baseUrl,
        bool includeImage, Func<CancellationToken, Task<QScreenContext?>>? recapture = null,
        CancellationToken cancellationToken = default, int maxResponseTokens = 8192, string? customSystemPrompt = null,
        string reasoningEffort = "auto", QContextPolicy contextPolicy = QContextPolicy.Existing, bool webSearch = false)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return;
        Cancel();
        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        long generation;
        lock (_gate) { _activeCts = linked; generation = ++_generation; }
        void Emit(QSessionSnapshot value)
        {
            lock (_gate) { if (generation != _generation) return; _snapshot = value; }
            Changed?.Invoke(value);
        }
        var token = linked.Token;
        var finished = new List<AssistantActionFeedback>();
        AssistantActionFeedback StartAction(AssistantControlRequest? action)
        {
            var feedback = new AssistantActionFeedback(Interlocked.Increment(ref _actionSequence), action?.Command ?? "Island", action?.Argument ?? "", AssistantActionPhase.Working);
            Emit(Snapshot with { State = QRunState.Thinking, Prompt = prompt, Response = "", Error = null, Context = null, Status = "Using island controls…", Action = feedback, EarlierActions = finished.ToArray() });
            return feedback;
        }
        void FinishAction(AssistantActionFeedback feedback, AssistantControlResult result)
        {
            var receipt = feedback with { Phase = result.Success ? AssistantActionPhase.Succeeded : AssistantActionPhase.Failed,
                Message = result.Message, Level = result.Level };
            finished.Add(receipt);
            Emit(Snapshot with { Action = receipt });
        }
        void Complete(string answer, QScreenContext? context, string status = "Complete")
        {
            lock (_gate)
            {
                if (generation != _generation) return;
                _history.Add(new QMessage("user", prompt)); _history.Add(new QMessage("assistant", answer));
                while (_history.Count > 8) _history.RemoveAt(0);
            }
            Emit(Snapshot with { State = QRunState.Complete, Prompt = prompt, Mode = mode, Context = context,
                ProviderId = providerId, Model = model, Response = answer, IsSearching = false, Status = status, Error = null });
        }
        try
        {
            Emit(Snapshot with { Action = null, EarlierActions = null, IsSearching = false, SearchUsed = false, Sources = null, SearchNotice = null, SearchSuggestionsHtml = null });
            var controls = mode == QMode.Ask && contextPolicy == QContextPolicy.None ? _controls : null;
            var steps = controls is null ? [prompt] : AssistantControlProtocol.SplitSteps(prompt);
            async Task RunStepsAsync(IAssistantControls executor, AssistantControlRequest[]? proposed)
            {
                var messages = new List<string>();
                for (var i = 0; i < steps.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var step = steps[i];
                    var local = proposed is null || executor.CanHandleDirect(step);
                    var action = local ? executor.DescribeDirect(step) : proposed![i];
                    var feedback = StartAction(action);
                    token.ThrowIfCancellationRequested();
                    AssistantControlResult? result;
                    try
                    {
                        result = local
                            ? await executor.TryExecuteDirectAsync(step, token).ConfigureAwait(false)
                            : await executor.ExecuteAsync(action!, token).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException && steps.Length > 1)
                    {
                        result = new(false, "The control did not confirm this action.");
                    }
                    token.ThrowIfCancellationRequested();
                    result ??= new(false, "This action is unavailable.");
                    FinishAction(feedback, result);
                    messages.Add(result.Success || steps.Length == 1 ? result.Message : $"Failed at “{step}”. {result.Message}");
                    if (!result.Success)
                    {
                        if (i + 1 < steps.Length)
                            messages.Add("Skipped “" + string.Join("”, “", steps.Skip(i + 1)) + "”.");
                        break;
                    }
                }
                Complete(string.Join(" ", messages), null,
                    finished[^1].Phase == AssistantActionPhase.Failed ? "Action failed" : "Complete");
            }
            if (controls is not null && AssistantControlProtocol.CanRunLocally(controls, steps))
            {
                await RunStepsAsync(controls, null).ConfigureAwait(false);
                return;
            }
            var provider = providers.Find(providerId);
            if (provider is null) throw new InvalidOperationException($"Provider '{providerId}' is not available.");

            var context = contextPolicy == QContextPolicy.None ? null : Snapshot.Context;
            if (contextPolicy != QContextPolicy.None && recapture is not null)
            {
                Emit(Snapshot with { State = QRunState.Capturing, Prompt = prompt, Mode = mode, Error = null, Response = string.Empty, ProviderId = providerId, Model = model, Status = "Reading screen…", Action = null });
                context = await recapture(token).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            Emit(Snapshot with { State = QRunState.Thinking, Prompt = prompt, Mode = mode, Context = context, Response = string.Empty, Error = null, ProviderId = providerId, Model = model, Status = "Thinking…", Action = null });
            QMessage[] history;
            lock (_gate) history = _history.ToArray();
            var canSearch = mode == QMode.Ask && !QWebSearch.OptOut().IsMatch(prompt);
            var requested = canSearch && QWebSearch.ExplicitLookup().IsMatch(prompt);
            var allowed = canSearch && webSearch && QWebSearch.Supports(providerId, model);
            var request = new QRequest(mode, prompt, context, history, model,
                includeImage && context?.HasImage == true && provider.Info.Capabilities.HasFlag(QProviderCapabilities.Images),
                Math.Clamp(maxResponseTokens, 2048, 32768), customSystemPrompt, reasoningEffort, controls?.Instructions, allowed);
            var response = new System.Text.StringBuilder();
            if (requested && !allowed)
                Emit(Snapshot with { SearchNotice = webSearch ? QWebSearch.Description(providerId, model)
                    : "Web search is off. Turn on Automatic web search in Sutra Assistant settings to look this up." });
            await foreach (var item in provider.StreamAsync(request, credential, baseUrl, token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                switch (item)
                {
                    case QStreamEvent.Started:
                        Emit(Snapshot with { State = QRunState.Streaming, Status = Snapshot.IsSearching ? Snapshot.Status : "Sutra Assistant is responding…" });
                        break;
                    case QStreamEvent.Text text:
                        response.Append(text.Value);
                        var currentResponse = response.ToString();
                        if (controls is null || !AssistantControlProtocol.MustBuffer(currentResponse))
                            Emit(Snapshot with { State = QRunState.Streaming, Response = currentResponse, IsSearching = false, Status = "Sutra Assistant is responding…" });
                        break;
                    case QStreamEvent.Search search:
                        Emit(Snapshot with { IsSearching = search.Active, SearchUsed = Snapshot.SearchUsed || search.Confirmed, Status = search.Detail ?? (search.Active ? "Searching the web…" : "Reading sources…") });
                        break;
                    case QStreamEvent.Source source:
                        var sources = (Snapshot.Sources ?? []).ToList();
                        var index = sources.FindIndex(s => s.Url == source.Value.Url && s.StartIndex == source.Value.StartIndex && s.EndIndex == source.Value.EndIndex);
                        if (index >= 0) sources[index] = source.Value;
                        else if (sources.Count < 100) sources.Add(source.Value);
                        Emit(Snapshot with { Sources = sources.ToArray(), SearchUsed = true });
                        break;
                    case QStreamEvent.SearchNotice notice:
                        Emit(Snapshot with { SearchNotice = notice.Message, IsSearching = false });
                        break;
                    case QStreamEvent.SearchSuggestions suggestions:
                        Emit(Snapshot with { SearchSuggestionsHtml = suggestions.Html });
                        break;
                    case QStreamEvent.Failed failed:
                        throw failed.Exception ?? new InvalidOperationException(failed.Message);
                    case QStreamEvent.Completed:
                        break;
                }
            }

            var answer = response.ToString().Trim();
            if (requested && allowed && !Snapshot.SearchUsed && Snapshot.SearchNotice is null)
                Emit(Snapshot with { SearchNotice = "The provider didn’t confirm a web lookup for this answer." });
            if (answer.Length == 0)
                throw new InvalidOperationException("The provider returned an empty response. Retry the question or switch models.");
            if (controls is not null && AssistantControlProtocol.MustBuffer(answer))
            {
                token.ThrowIfCancellationRequested();
                if (!AssistantControlProtocol.TryParseSteps(answer, steps.Length, out var actions))
                    throw new InvalidOperationException("I couldn't match every step to an island control. Nothing ran. Try shorter requests separated by ‘then’.");
                if (steps.Any(step => !AssistantControlProtocol.AllowsMutation(step) || string.IsNullOrWhiteSpace(step))
                    && (steps.Length > 1 || actions[0].Command is not ("Status" or "GetSetting" or "ListOutputs")))
                { Complete("No island control was changed. Ask for the action directly when you want me to run it.", context); return; }
                await RunStepsAsync(controls, actions).ConfigureAwait(false);
                return;
            }
            Complete(answer, context);
        }
        catch (OperationCanceledException)
        {
            Emit(Snapshot with { State = QRunState.Cancelled, SearchNotice = Snapshot.IsSearching ? "Search stopped." : Snapshot.SearchNotice, IsSearching = false, Status = "Cancelled", Action = Snapshot.Action is { Phase: AssistantActionPhase.Working } action ? action with { Phase = AssistantActionPhase.Cancelled, Message = "Action stopped." } : Snapshot.Action });
        }
        catch (Exception ex)
        {
            Emit(Snapshot with { State = QRunState.Error, SearchNotice = Snapshot.IsSearching ? "Web search did not finish. " + ex.Message : Snapshot.SearchNotice, IsSearching = false, Status = "Sutra Assistant could not respond", Error = ex.Message, Action = Snapshot.Action is { Phase: AssistantActionPhase.Working } action ? action with { Phase = AssistantActionPhase.Failed, Message = "Action could not be completed." } : Snapshot.Action });
        }
        finally
        {
            lock (_gate) if (ReferenceEquals(_activeCts, linked)) _activeCts = null;
            linked.Dispose();
        }
    }

    public void Cancel()
    {
        QSessionSnapshot? cancelled = null;
        lock (_gate)
        {
            ++_generation;
            if (_activeCts is { } active)
            {
                _activeCts = null;
                active.Cancel();
                _snapshot = cancelled = _snapshot with { State = QRunState.Cancelled, IsSearching = false, Status = "Cancelled", Action = _snapshot.Action is { Phase: AssistantActionPhase.Working } action ? action with { Phase = AssistantActionPhase.Cancelled, Message = "Action stopped." } : _snapshot.Action };
            }
        }
        if (cancelled is not null) Changed?.Invoke(cancelled);
    }

    public void Clear()
    {
        Cancel();
        lock (_gate) _history.Clear();
        Publish(new QSessionSnapshot(QRunState.Idle, QMode.Ask, string.Empty, string.Empty, "Ready", null, null, "", ""));
    }

    private void Publish(QSessionSnapshot snapshot)
    {
        lock (_gate) _snapshot = snapshot;
        Changed?.Invoke(snapshot);
    }

    public void Dispose() => Clear();
}
