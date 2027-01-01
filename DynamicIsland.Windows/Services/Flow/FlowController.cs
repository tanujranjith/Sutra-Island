using System.Runtime.InteropServices;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Services.Flow;

/// <summary>
/// Sutra Flow: hold Right Ctrl, speak, let go, and clean text lands where the cursor is.
/// Owns the whole loop (key → microphone → Whisper → cleanup → paste) and publishes
/// one <see cref="FlowStatus"/> the island's dot display draws from.
/// </summary>
public sealed partial class FlowController : IDisposable
{
    private static readonly TimeSpan AiTimeout = TimeSpan.FromSeconds(8);

    private readonly AppSettings _settings;
    private readonly SettingsService _settingsService;
    private readonly Dispatcher _ui;
    private readonly LoggingService _log;
    private readonly FlowHotkeyHook _hook;
    private readonly FlowRecorder _recorder;
    internal async Task<float[]> RecordCalibrationAsync(CancellationToken token)
    {
        if (Busy) throw new FlowException("Finish dictation before testing.");
        using var recorder = new FlowRecorder(_log) { PreferredDevice = () => _settings.FlowMicrophone };
        token.ThrowIfCancellationRequested();
        recorder.Start();
        await Task.Delay(TimeSpan.FromSeconds(9), token);
        var take = await recorder.StopAsync();
        if (take.VoicedSeconds < 1)
        {
            Array.Clear(take.Samples);
            throw new FlowException("Too little speech detected. Check your microphone and try again.");
        }
        return take.Samples;
    }
    private readonly FlowAiCleaner _ai;
    private readonly FlowPipeline _pipeline;
    private readonly FlowTextInjector _injector;
    private readonly FlowAudioDucker _ducker;
    private readonly FlowSounds _sounds;
    /// <summary>The app that was in front when the push-to-talk key went down (process name).</summary>
    private volatile string? _targetApp;
    private bool _ducking;
    private string? _heldText;
    private DispatcherTimer? _heldTimer;
    private long _heldUntil;
    public int HeldSeconds => (int)Math.Max(0, (_heldUntil - Environment.TickCount64 + 999) / 1000);
    public event EventHandler? HeldTimeChanged;
    /// <summary>How long undelivered dictation stays available to copy (memory only, never saved).</summary>
    private static readonly TimeSpan HoldFor = TimeSpan.FromMinutes(2);

    public WhisperEngine Engine { get; }
    public FlowStatus Status { get; private set; } = new(FlowState.Idle);
    /// <summary>Raised on the UI thread whenever <see cref="Status"/> changes.</summary>
    public event EventHandler<FlowStatus>? StatusChanged;
    /// <summary>Current microphone loudness, 0..1 (any thread).</summary>
    public float Level => _pipeline.Level;

    public FlowController(AppSettings settings, SettingsService settingsService, Dispatcher ui, LoggingService log,
        DynamicIsland.Q.Core.IQProviderRegistry providers, Q.IQSecretStore secrets)
    {
        _settings = settings;
        _settingsService = settingsService;
        _ui = ui;
        _log = log;
        Engine = new WhisperEngine(log, () => _settings.FlowLanguage) { Quality = () => SpeechDevice.Choice(_settings), Backend = () => _settings.FlowBackend };
        _hook = new FlowHotkeyHook(log, () => _pipeline?.IsRecording == true);
        _recorder = new FlowRecorder(log) { PreferredDevice = () => _settings.FlowMicrophone };
        _sounds = new FlowSounds(log);
        _ai = new FlowAiCleaner(settings, providers, secrets, log);
        _injector = new FlowTextInjector(log, ui);
        _ducker = new FlowAudioDucker(log);
        _pipeline = new FlowPipeline(_recorder, _injector, () => _settings.FlowEnabled,
            TranscribeAsync, CleanAsync, Publish, OnPasted, Hold, (message, ex) => _log.Error(message, ex));
        // The hook's worker calls these one at a time; each returns at once (Release hands the
        // slow work to a task after marking the session busy), so key events never queue up behind it.
        _hook.CaptureTargetAtPress = _injector.CaptureTarget;
        _pipeline.PasteMeasured = ms => _pasteMs = ms;
        _hook.Pressed += HoldStart;
        _hook.Toggle = ToggleHandsFree;
        _hook.Writing = SwitchToWriting;
        _hook.HandsFree = () => _mode == "Hands-free" && _pipeline.IsRecording;
        _hook.Released += HoldEnd;
        _hook.Cancelled += CancelTake;
        _hook.EscapeActive = () => _pipeline.IsBusy;
        _keys = new FlowShortcuts(this);
        _tick.Tick += (_,_) => UpdateBar();
        _expiry.Tick += (_,_) => Purge();
    }

    public string? AiUnavailableReason => _ai.Unavailable();
    /// <summary>The AI cleanup side, for the settings page (provider list, effective model, key check).</summary>
    public FlowAiCleaner Ai => _ai;

    public void Start()
    {
        _ducker.RecoverFromCrash();
        ApplySettings();
        _hook.Start();
    }

    /// <summary>Call after Flow settings change. Turning Flow off abandons a dictation in progress.</summary>
    public void ApplySettings()
    {
        _hook.Configure(_settings.FlowEnabled, string.IsNullOrWhiteSpace(_settings.FlowHoldKey) ? FlowKeyGate.KeyFor(_settings.FlowPushKey) : -1);
        _hook.LockKeys = _settings.FlowLock;
        _hook.DoubleTap = _settings.FlowDoubleTap;
        _keys.Configure(_settings);
        if (!_settings.FlowHistory) History.Clear(); else Purge();
        if (_settings.FlowEnabled) _ = PrepareModelAsync();
        else { Engine.ClearPendingDownload(); _pipeline.Disable(); }
    }

    private IReadOnlyList<string> Vocabulary() =>
        FlowWriting.Terms(_settings, _targetApp);

    private async Task<string> TranscribeAsync(FlowRecording recording, CancellationToken token)
    {
        _partial?.Cancel();
        _speechStart = Environment.TickCount64;
        if (!Engine.IsModelInstalled)
        {
            throw new FlowException(Engine.IsDownloading ? Engine.ModelStatusText
                : "Download a speech model in Settings → Sutra Flow.");
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(recording.Seconds * 2, 60, 240)));
        try
        {
            var committed = _committed;
            var audio = recording.Samples[committed.Offset..];
            string? terms = _settings.FlowContext && _nearby != null ? await _nearby.ConfigureAwait(false) : null;
            return await Task.Run(async () =>
            {
                _signal = SpeechSignal.Prepare(audio, _settings.FlowDenoise);
                if (committed.Offset>0 && audio.All(x=>Math.Abs(x)<.015f)) return committed.Text;
                var tail = await Engine.TranscribeAsync(audio, Vocabulary(), limit.Token, _settings.FlowExpressive,
                    hint: ContextTail(committed.Text), retry: _settings.FlowRetry && !Economy, localTerms: terms);
                return SpeechSignal.Join(committed.Text,tail);
            }, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && limit.IsCancellationRequested)
        {
            throw new FlowException("Transcription timed out. Try a shorter recording.");
        }
    }

    private string? _lastPasted;

    /// <summary>Raised (UI thread) when words you corrected were added to the dictionary.</summary>
    public event EventHandler<IReadOnlyList<string>>? VocabularyLearned;

    private async Task<string> CleanAsync(string raw, CancellationToken token)
    {
        _lastPasted = null;
        _speechMs = Environment.TickCount64 - _speechStart;
        var start = Environment.TickCount64;
        var text = await ComposeAsync(raw, token).ConfigureAwait(false);
        if (_settings.FlowCompare && _mode is ("Hold" or "Hands-free") && text != raw && _safeField &&
            !FlowWriting.Excluded(_settings,_targetApp) && _profile!="Terminal")
        {
            var choice=await _ui.InvokeAsync(()=>ReviewAsync(text,"Cleanup",token,raw)).Task.Unwrap();
            text = FlowWriting.ChooseCleanup(choice, raw, text);
        }
        _cleanMs = Environment.TickCount64 - start;
        if (_destination != null) _destination.CopyOnMove = _mode is "Hold" or "Hands-free";
        _lastPasted = text;
        return text;
    }

    private async Task<string> DictationTextAsync(string raw, CancellationToken token)
    {
        var app = _targetApp;
        var inEditor = _settings.FlowCodeVariables && _profile == "Code";
        var text = await CleanTextAsync(raw, inEditor ? app : null, token).ConfigureAwait(false);
        if (inEditor) text = FlowCodeText.ApplySpokenCasing(text);
        if (_settings.FlowFileTagging && FlowCodeText.TakesFileTags(app)) text = FlowCodeText.TagFiles(text);
        return text;
    }

    private async Task<string> CleanTextAsync(string raw, string? codeApp, CancellationToken token)
    {
        if (_settings.FlowCleanup == FlowCleanupMode.Off) return raw;
        var text = FlowTextCleaner.Basic(raw, _settings.FlowExpressive, _settings.FlowSmartFormatting);
        if (_settings.FlowCleanup != FlowCleanupMode.Ai || _settings.FlowQuickClean && FlowWriting.Simple(raw)) return text;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(AiTimeout);
        try { return await _ai.CleanAsync(text, Vocabulary(), limit.Token, codeApp, _profile).ConfigureAwait(false) ?? text; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return text; } // AI too slow: keep Basic
    }

    /// <summary>Runs on the hook's event worker, not inside the hook callback.</summary>
    private void CaptureTargetApp(FlowTarget? target)
    {
        try
        {
            var hwnd = target?.AtPress.Window ?? 0;
            GetWindowThreadProcessId(hwnd, out var pid);
            using var process = pid == 0 ? null : System.Diagnostics.Process.GetProcessById((int)pid);
            _targetApp = process?.ProcessName;
        }
        catch { _targetApp = null; }
    }

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    /// <summary>Show "Dictating with Sutra Flow" on the island while listening.</summary>
    public bool CreatorMode => _settings.FlowCreatorMode;

    /// <summary>True while a dictation that couldn't be pasted is waiting for the user to copy it.</summary>
    public bool HasHeldText => _heldText is not null && HeldSeconds > 0;
    /// <summary>Raised on the UI thread when held text appears or goes away.</summary>
    public event EventHandler? HeldTextChanged;

    private void Hold(string text)
    {
        if (!_ui.CheckAccess()) { _ui.BeginInvoke(() => Hold(text)); return; }
        HeldVersion++;
        _heldText = text;
        _heldTimer?.Stop();
        _heldUntil = Environment.TickCount64 + (long)HoldFor.TotalMilliseconds;
        _heldTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _heldTimer.Tick += (_, _) =>
        {
            if (!HasHeldText) ClearHeld();
            else HeldTimeChanged?.Invoke(this, EventArgs.Empty);
        };
        _heldTimer.Start();
        HeldTextChanged?.Invoke(this, EventArgs.Empty);
    }

    internal int HeldVersion { get; private set; }

    /// <summary>Copies the held dictation because the user asked to (UI thread). Clears it afterwards.</summary>
    public bool CopyHeldText()
    {
        if (!HasHeldText || _heldText is not { } text) return false;
        var copied = _injector.CopyForUser(text);
        if (copied) ClearHeld();
        return copied;
    }

    internal void ClearHeld()
    {
        _heldTimer?.Stop();
        if (_heldText is null) return;
        _heldText = null;
        HeldTextChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnPasted(int words)
    {
        _totalMs = Environment.TickCount64 - _released;
        if (_lastPasted is { } final && _settings.FlowHistory && _safeField && !FlowWriting.Excluded(_settings, _targetApp))
            { var app=_targetApp!; _ui.BeginInvoke(() => Remember(final,app)); }
        _settings.FlowWordsDictated += words;
        _ = SaveSettingsQuietly();
        if (_mode is ("Hands-free" or "Hold") && !FlowWriting.Excluded(_settings,_targetApp) && _settings.FlowAutoDictionary && _lastPasted is { } pasted && _injector.LastPastedElementId is { } id)
            _ = WatchForCorrectionsAsync(pasted, id, _injector.LastPastedWindow);
    }

    /// <summary>
    /// Auto-add to dictionary: reads the field right after the paste and again a little later. Words
    /// you retyped that closely resemble a pasted word (Cirk → Circ) are added to the vocabulary.
    /// Only fields that expose their text to UI Automation can be checked.
    /// </summary>
    private async Task WatchForCorrectionsAsync(string pasted, string expectedId, nint expectedWindow)
    {
        try
        {
            await Task.Delay(500).ConfigureAwait(false);
            var (id, before) = await Task.Run(() => FlowTextInjector.ReadFocusedText(expectedId, expectedWindow)).ConfigureAwait(false);
            if (id is null || string.IsNullOrEmpty(before) || before.Length > 20000) return;
            var first = FlowCorrections.Words(pasted).FirstOrDefault();
            if (first is null || !before.Contains(first, StringComparison.Ordinal)) return; // can't see our text in this field
            foreach (var wait in new[] { 10, 15 })
            {
                await Task.Delay(TimeSpan.FromSeconds(wait)).ConfigureAwait(false);
                if (!_settings.FlowAutoDictionary) return;
                var (nowId, after) = await Task.Run(() => FlowTextInjector.ReadFocusedText(expectedId, expectedWindow)).ConfigureAwait(false);
                if (nowId != id || after is null) return; // you moved on
                var learned = FlowCorrections.Find(pasted, before, after, Array.Empty<string>());
                if (learned.Count == 0) continue;
                await _ui.InvokeAsync(() =>
                {
                    foreach (var w in learned) if (_settings.FlowVocabulary.Count < 300 && !_settings.FlowVocabulary.Contains(w, StringComparer.OrdinalIgnoreCase)) _settings.FlowVocabulary.Add(w);
                    foreach (var word in learned)
                    {
                        var hits = _settings.FlowCorrectionCounts;
                        if (hits.Count < 300 || hits.ContainsKey(word))
                            hits[word] = Math.Min(10000,hits.GetValueOrDefault(word)) + 1;
                    }
                    _settings.FlowLearned = string.Join(", ", learned.Concat((_settings.FlowLearned ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.OrdinalIgnoreCase).Take(100));
                    VocabularyLearned?.Invoke(this, learned);
                });
                _log.Info($"Sutra Flow: added {learned.Count} corrected word(s) to the dictionary.");
                await SaveSettingsQuietly().ConfigureAwait(false);
                return;
            }
        }
        catch (Exception ex) { _log.Debug($"Sutra Flow: correction check skipped ({ex.Message})."); }
    }

    private async Task SaveSettingsQuietly()
    {
        try { await _settingsService.SaveAsync(_settings).ConfigureAwait(false); }
        catch (Exception ex) { _log.Debug($"Sutra Flow: settings save skipped ({ex.Message})."); }
    }

    private string? _lastPublishedMode;
    private void Publish(FlowStatus status)
    {
        if (!_ui.CheckAccess()) { _ui.BeginInvoke(() => Publish(status)); return; }
        // A tap or a quick shortcut publishes Idle while Status is already Idle; ducking still has
        // to be re-evaluated, or the audio lowered at key-down would stay lowered.
        PresentTake(status);
        var modeChanged = _lastPublishedMode != Mode;
        _lastPublishedMode = Mode;
        if (Status == status)
        {
            UpdateDucking(status.State);
            if (modeChanged && status.State == FlowState.Listening) PresentationChanged?.Invoke();
            return;
        }
        var previous = Status.State;
        Status = status;
        UpdateDucking(status.State);
        PlayCue(previous, status.State);
        _log.Debug($"Sutra Flow: {status.State} {status.Detail}");
        StatusChanged?.Invoke(this, status);
    }

    private void PlayCue(FlowState from, FlowState to)
    {
        if (!_settings.FlowSounds || from == to) return;
        if (to == FlowState.Listening) _sounds.PlayStart();
        else if (to == FlowState.Polishing && from is FlowState.Listening or FlowState.Released) _sounds.PlayStop(); // after the mic's tail, so it isn't recorded
        else if (to == FlowState.Error) _sounds.PlayError();
    }

    /// <summary>Music goes down when listening starts and comes back once the recording's tail is captured.</summary>
    /// <summary>
    /// Lowers other audio the moment the key goes down. Waiting for the island's Listening state
    /// (about 0.3 s later) let the microphone record full-volume music at the start of every take,
    /// which Whisper turned into stray words.
    /// </summary>
    private void DuckOnPress()
    {
        if (!_settings.FlowEnabled || !_settings.FlowDuckAudio || _pipeline.IsBusy) return;
        lock (_duckGate)
        {
            _flowWantsDuck = true;
            ApplyDucking();
        }
    }

    private void UpdateDucking(FlowState state)
    {
        lock (_duckGate)
        {
            _flowWantsDuck = (state is FlowState.Listening or FlowState.Released) && _flowWantsDuck
                || state == FlowState.Listening && _pipeline.IsRecording;
            ApplyDucking();
        }
    }

    /// <summary>
    /// Sutra Assistant's voice chat uses the same setting: other audio stays lowered while it
    /// listens, thinks, and speaks its reply, and comes back when the voice turn ends.
    /// </summary>
    public void SetAssistantVoiceActive(bool active)
    {
        lock (_duckGate)
        {
            _assistantWantsDuck = active;
            ApplyDucking();
        }
    }

    private readonly object _duckGate = new();
    private bool _flowWantsDuck;
    private bool _assistantWantsDuck;

    private void ApplyDucking()
    {
        var want = (_flowWantsDuck || _assistantWantsDuck) && (_ducking || _settings.FlowDuckAudio);
        if (want == _ducking) return;
        _ducking = want;
        if (want) _ducker.Duck(FlowDucking.GainFor(_settings.FlowDuckPercent));
        else _ducker.Restore();
    }

    /// <summary>Settings' Test button: lowers other audio for a moment, then puts it back. Returns the apps it lowered.</summary>
    public async Task<IReadOnlyList<string>?> TestDuckingAsync()
    {
        if (_ducking || Status.State != FlowState.Idle) return null; // a real dictation owns the ducker
        var lowered = await _ducker.DuckAsync(FlowDucking.GainFor(_settings.FlowDuckPercent)).ConfigureAwait(false);
        await Task.Delay(2500).ConfigureAwait(false);
        if (!_ducking) _ducker.Restore();
        return lowered;
    }

    public void Dispose()
    {
        _heldTimer?.Stop();
        _heldText = null;
        _partial?.Cancel();
        _expiry.Stop(); _tick.Stop();
        ResolveReview("Cancel");
        _keys.Dispose();
        _ducker.Dispose();
        _pipeline.Dispose();
        _hook.Dispose();
        _recorder.Dispose();
        Engine.Dispose();
    }
}
