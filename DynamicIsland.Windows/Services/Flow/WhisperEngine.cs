using System.Net.Http;
using System.Reflection;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace DynamicIsland.Windows.Services.Flow;

/// <summary>
/// On-device speech-to-text with whisper.cpp through Whisper.net.
/// Model files and optional GPU runtimes are verified against a fixed catalog.
/// </summary>
public sealed class WhisperEngine : IDisposable
{
    private const string ModelBaseUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/";
    private static readonly string[] NativeFiles = ["ggml-base-whisper.dll", "ggml-cpu-whisper.dll", "ggml-whisper.dll", "whisper.dll"];

    private readonly LoggingService _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<string> _language;
    private WhisperFactory? _factory;
    private int _disposed;
    private string? _factoryPath;
    private readonly SpeechModelDownloads _downloads;
    private readonly CancellationTokenSource _downloadStop = new();
    private static readonly TimeSpan DownloadIdleTimeout = TimeSpan.FromSeconds(90);
    private string? _failedModelPath;
    private volatile string? _invalidModelPath;
    private double _downloadProgress = -1;

    public event EventHandler? ModelStatusChanged;

    /// <param name="language">The Whisper language code to dictate in ("en", "auto", "es", ...).</param>
    public WhisperEngine(LoggingService log, Func<string>? language = null)
    {
        _log = log;
        _language = language ?? (() => "en");
        _downloads = new SpeechModelDownloads(DownloadAsync, Raise);
    }

    /// <summary>The language code in use; English gets the faster English-only model.</summary>
    public string Language => string.IsNullOrWhiteSpace(_language()) ? "en" : _language().Trim().ToLowerInvariant();
    public bool Multilingual => Language != "en";
    internal Func<string> Quality { get; set; } = () => "base";
    internal Func<string> Backend { get; set; } = () => "CPU";
    internal long LastLoadMs { get; private set; }
    internal long LoadMs { get; private set; }
    internal string Requested => SpeechDevice.FileFor(Quality(), Multilingual);
    internal string PathFor(string name) => Path.Combine(Folder,"models",name);
    internal bool Ready => Installed(PathFor(Requested));
    public string ModelFileName
    {
        get
        {
            var requested=Requested;
            if (Installed(PathFor(requested))) return requested;
            foreach(var name in new[]{"base","base-q5_1","tiny","tiny-q5_1","small-q5_1","small","medium-q5_0","medium","large-v3-turbo-q5_0","large-v3-turbo","large-v3-q5_0","large-v3"})
            {
                var fallback=SpeechDevice.FileFor(name,Multilingual);
                if (Installed(PathFor(fallback))) return fallback;
            }
            return requested;
        }
    }
    private string ModelName => "Whisper " + SpeechDevice.Label(ModelFileName);

    public static string Folder => Path.Combine(Infrastructure.AppDataPaths.Root, "SutraFlow");
    public string ModelPath => Path.Combine(Folder, "models", ModelFileName);
    internal bool Installed(string path) => _invalidModelPath != path && new FileInfo(path) is { Exists: true } file
        && file.Length == WhisperModelIntegrity.Size(file.Name) && file.Length > 0;
    public bool IsModelInstalled => Installed(ModelPath);
    public bool IsDownloading => _downloads.ActivePath != null || IsQueued;
    internal bool IsQueued => _downloads.IsQueued(PathFor(Requested));
    internal void ClearPendingDownload()
    {
        _downloads.ClearPending();
        Raise();
    }
    /// <summary>0..1 while downloading, otherwise -1.</summary>
    public double DownloadProgress => Volatile.Read(ref _downloadProgress);
    private string? _downloadError;
    public string? LastDownloadError => _failedModelPath == PathFor(Requested) ? _downloadError : null;

    public string ModelStatusText => _downloads.ActivePath is string active
        ? $"Downloading {SpeechDevice.Label(active)}… {Math.Max(0, DownloadProgress) * 100:0}%"
        : IsQueued ? $"{ModelName} will download next."
        : IsModelInstalled ? $"{ModelName} · active" + (Ready ? "" : " · using installed fallback")
        : LastDownloadError is { } error ? $"Download failed: {error}"
        : $"{ModelName} not installed";

    /// <summary>Starts the model download if it is missing. Safe to call repeatedly.</summary>
    internal Task DownloadApprovedAsync(string requested)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (requested!=Requested || WhisperModelIntegrity.Size(requested)==0) return Task.CompletedTask;
        var path = PathFor(requested);
        if (!Installed(path))
        {
            var request = _downloads.RequestAsync(path);
            if (IsQueued) Raise();
            return request;
        }
        _downloads.ClearPending();
        return Task.CompletedTask;
    }

    private async Task DownloadAsync(string modelPath)
    {
        if (Volatile.Read(ref _disposed) != 0 || Installed(modelPath)) return;
        _failedModelPath = null;
        _downloadError = null;
        Volatile.Write(ref _downloadProgress, 0);
        Raise();
        var modelName = Path.GetFileName(modelPath);
        var url = ModelBaseUrl + modelName;
        var part = modelPath + ".part";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
            var shutdown = _downloadStop.Token;
            using var http = new HttpClient { Timeout = DownloadIdleTimeout };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SutraIsland/1.3 (+https://github.com/tanujranjith/Sutra-Island)");
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, shutdown).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = WhisperModelIntegrity.Size(modelName);
            if (total <= 0 || new DriveInfo(Path.GetPathRoot(modelPath)!).AvailableFreeSpace < total + 100_000_000)
                throw new IOException("Check available disk space.");
            await using (var input = await response.Content.ReadAsStreamAsync(shutdown).ConfigureAwait(false))
            await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
            {
                var (read, digest) = await SpeechModelDownloads.CopyAndHashAsync(input, output, total, DownloadIdleTimeout, count =>
                {
                    Volatile.Write(ref _downloadProgress, Math.Min(0.999, count / (double)Math.Max(1, total)));
                    Raise();
                }, shutdown).ConfigureAwait(false);
                if (read != total || (response.Content.Headers.ContentLength is long expected && read != expected))
                    throw new IOException("the download was incomplete");
                if (!WhisperModelIntegrity.Matches(digest, WhisperModelIntegrity.ExpectedSha256(modelName)))
                    throw new IOException("the speech model failed its integrity check");
            }
            File.Move(part, modelPath, overwrite: true);
            if (_invalidModelPath == modelPath) _invalidModelPath = null;
            _log.Info("Sutra Flow: speech model downloaded.");
        }
        catch (Exception ex)
        {
            try { if (File.Exists(part)) File.Delete(part); } catch { }
            if (Volatile.Read(ref _disposed) != 0) return;
            _downloadError = ex switch
            {
                OperationCanceledException => "no data arrived for 90 seconds. Check your connection and retry.",
                HttpRequestException => "check your internet connection",
                _ => ex.Message
            };
            _failedModelPath = modelPath;
            _log.Error("Sutra Flow: speech model download failed.", ex);
        }
        finally
        {
            Volatile.Write(ref _downloadProgress, -1);
        }
    }

    private void Raise() => ModelStatusChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Load and verify the model before the first wake utterance arrives.</summary>
    public async Task WarmUpAsync(CancellationToken token)
    {
        if (!IsModelInstalled || Volatile.Read(ref _disposed) != 0) return;
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            GetFactory();
        }
        finally { _gate.Release(); }
    }

    /// <summary>Transcribes 16 kHz mono samples. The vocabulary nudges spelling of names and terms.</summary>
    /// <param name="expressive">Prompts Whisper with written-out hesitations so it keeps "uhh" and "ohhh" instead of dropping them.</param>
    public async Task<string> TranscribeAsync(float[] samples, IReadOnlyList<string> vocabulary, CancellationToken token, bool expressive = false, string? hint = null, int? maxThreads = null, bool retry = false, string? benchmark = null, string? localTerms = null)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (benchmark == null && !IsModelInstalled) throw new FlowException("Speech model still downloading");
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            var path = benchmark ?? ModelPath;
            async Task<(string Text,double Score)> Decode(bool beam, string model)
            {
                var factory = GetFactory(model);
                var builder = factory.CreateBuilder()
                    .WithLanguage(benchmark == null ? Language : "en")
                    .WithThreads(Math.Clamp(Environment.ProcessorCount - 1, 1, maxThreads ?? 8))
                    .WithProbabilities();
                if (samples.Length <= FlowRecorder.SampleRate * 25) builder.WithNoContext();
                if (beam) builder.WithBeamSearchSamplingStrategy(b=>b.WithBeamSize(3));
                if (samples.Length <= FlowRecorder.SampleRate * 25) builder = builder.WithSingleSegment();
                var prompt = new List<string>();
                // Whisper copies the style of its prompt; a prompt full of hesitations makes it write them down.
                if (!string.IsNullOrWhiteSpace(hint)) prompt.Add(hint);
                if (expressive) prompt.Add("Umm, uhhh... hmm. Ohhh, okay. Uh, I was like, ahhh, wow!");
                if (!string.IsNullOrEmpty(localTerms)) prompt.Add(localTerms);
                if (vocabulary.Count > 0) prompt.Add("Vocabulary: " + string.Join(", ", vocabulary.Take(60)) + ".");
                if (prompt.Count > 0) builder = builder.WithPrompt(string.Join(" ", prompt));
                await using var processor = builder.Build();
                // Whisper handles short clips poorly; pad to at least one second of silence.
                if (samples.Length < FlowRecorder.SampleRate)
                    Array.Resize(ref samples, FlowRecorder.SampleRate);
                var parts = new List<string>();
                double probability=0;
                await foreach (var segment in processor.ProcessAsync(samples, token).ConfigureAwait(false))
                {
                    parts.Add(segment.Text);
                    probability+=segment.Probability;
                }
                return (FlowTextCleaner.StripWhisperArtifacts(string.Join(" ", parts)),probability/Math.Max(parts.Count,1));
            }
            var first=await Decode(false,path).ConfigureAwait(false);
            if (!retry || samples.Length>12*FlowRecorder.SampleRate) return first.Text;
            bool loop=SpeechSignal.Loop(first.Text);
            if (!loop && (first.Score<=0 || first.Score>=.58)) return first.Text;
            var larger=PathFor(SpeechDevice.FileFor("small-q5_1",Multilingual));
            var secondPath=path==ModelPath && (Path.GetFileName(path).StartsWith("ggml-tiny") || Path.GetFileName(path).StartsWith("ggml-base")) && Installed(larger) ? larger : path;
            try
            {
                var second=await Decode(true,secondPath).ConfigureAwait(false);
                if (second.Text.Length>0 && !SpeechSignal.Loop(second.Text) && (loop || second.Score>first.Score))
                    return second.Text;
            }
            catch (Exception) when (!token.IsCancellationRequested) { /* Keep the initial decode. */ }
            return loop ? "" : first.Text;
        }
        finally { _gate.Release(); }
    }

    private WhisperFactory GetFactory(string? selected = null)
    {
        var path = selected ?? ModelPath;
        LastLoadMs = 0;
        if (_factory is not null && _factoryPath == path) return _factory;
        var load = System.Diagnostics.Stopwatch.StartNew();
        _factory?.Dispose(); // the language changed between English and multilingual
        _factory = null;
        // Existing models are checked before the native parser sees them, too.
        if (!Installed(path) || !WhisperModelIntegrity.CheckFile(path, Path.GetFileName(path)))
        {
            _invalidModelPath = path;
            Raise();
            throw new FlowException("Speech model failed verification; download it again in Settings");
        }
        ExtractNatives();
        try
        {
            _factory = WhisperFactory.FromPath(path);
            _factoryPath = path;
            LastLoadMs = LoadMs = load.ElapsedMilliseconds;
        }
        catch (Exception ex)
        {
            _log.Error("Sutra Flow: whisper failed to load. whisper.cpp needs the Microsoft Visual C++ 2015-2022 Redistributable (x64), including vcomp140.dll.", ex);
            throw new FlowException("Install the Microsoft Visual C++ Redistributable (x64)");
        }
        _log.Info($"Sutra Flow: whisper loaded ({RuntimeOptions.LoadedLibrary}).");
        return _factory;
    }

    /// <summary>
    /// Whisper.net looks for natives in "&lt;dir&gt;\runtimes\win-x64". A single-file exe has no
    /// such folder, so the DLLs embedded at build time are written to the data folder and
    /// the loader is pointed there. Rewritten whenever the app version changes.
    /// </summary>
    private void ExtractNatives()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0";
        var root = Path.Combine(Folder, "runtime", version);
        try { ExtractNativesTo(root); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Restricted desktop processes may read LocalAppData but not create files there.
            _log.Info($"Sutra Flow: speech runtime data folder unavailable ({ex.Message}); trying the app folder.");
            root = Path.Combine(AppContext.BaseDirectory, "SutraFlowRuntime", version);
            try { ExtractNativesTo(root); }
            catch (Exception fallback) when (fallback is UnauthorizedAccessException or IOException)
            {
                _log.Error("Sutra Flow: could not extract speech engine files.", fallback);
                throw new FlowException("Speech engine files cannot be written; check folder permissions");
            }
        }
        RuntimeOptions.LibraryPath = Path.Combine(root, "whisper.dll");
        if (RuntimeOptions.LoadedLibrary is null) SpeechRuntime.Configure(root, Backend());
    }

    private static void ExtractNativesTo(string root)
    {
        var target = Path.Combine(root, "runtimes", "win-x64");
        Directory.CreateDirectory(target);
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var name in NativeFiles)
        {
            var path = Path.Combine(target, name);
            if (File.Exists(path) && new FileInfo(path).Length > 0) continue;
            using var stream = assembly.GetManifestResourceStream("SutraFlow.Native.win-x64." + name)
                ?? throw new FlowException("Speech engine files are missing from this build");
            // Publish only complete files, even when extraction is interrupted.
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.CopyTo(file);
                File.Move(temporary, path, overwrite: true);
            }
            finally { try { File.Delete(temporary); } catch { } }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _downloads.ClearPending();
        _downloadStop.Cancel();
        // Do not dispose native state under an in-flight transcription. The caller cancels its
        // session; cleanup waits without blocking the UI and no new transcription can enter.
        _ = Task.Run(CleanupWhenIdleAsync);
    }

    private async Task CleanupWhenIdleAsync()
    {
        try
        {
            await DeferredEngineDisposal.RunAsync(_gate, () => { _factory?.Dispose(); _factory = null; }).ConfigureAwait(false);
        }
        catch (Exception ex) { _log.Error("Sutra Flow: speech engine cleanup failed.", ex); }
        try { await _downloads.CurrentWork.ConfigureAwait(false); }
        catch (Exception ex) { _log.Error("Sutra Flow: speech download cleanup failed.", ex); }
        finally { _downloadStop.Dispose(); }
    }
}
