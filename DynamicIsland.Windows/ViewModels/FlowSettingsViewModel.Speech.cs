using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Services.Flow;
using DynamicIsland.Windows.Models;
using System.Windows;

namespace DynamicIsland.Windows.ViewModels;

public sealed partial class FlowSettingsViewModel
{
    public RelayCommand BenchmarkCommand { get; }
    public bool CanTestSpeed => Calibrating || _flow.Engine.IsModelInstalled;
    public RelayCommand RuntimeCommand { get; }
    private CancellationTokenSource? _calibration;
    private bool _installing;
    private string _report = DefaultReport;
    private const string DefaultReport = "Test installed models on one device at a time. No microphone or internet needed.";
    public string Report => _report == DefaultReport && !_flow.Engine.IsModelInstalled
        ? "Download a model above to test it. The test runs locally without your microphone." : _report;
    public bool Calibrating => _calibration != null;
    public bool AnimateBenchmark => Calibrating && _settings.AnimationIntensity != AnimationIntensity.Reduced;
    public bool AnimateSpeech => _settings.AnimationIntensity != AnimationIntensity.Reduced;
    public string RunLabel => Calibrating ? "Cancel test" : "Test speed";
    public sealed record Option(string Id, string Title)
    {
        public override string ToString() => Title;
    }
    public Option[] Modes { get; } = [
        new("Automatic","Automatic · Recommended"), new("Efficiency","Save power · Compact Base"),
        new("Balanced","Everyday · Base"), new("Accuracy","More accurate · Small"),
        new("Maximum Accuracy","Highest accuracy · Large v3"), new("Custom","Choose a model…")];
    public Option[] Families { get; } = [
        new("tiny","Tiny · Quick notes"), new("base","Base · Everyday"),
        new("small","Small · Better accuracy"), new("medium","Medium · Detailed speech"),
        new("large-v3-turbo","Large v3 Turbo · Faster"), new("large-v3","Large v3 · Accuracy first")];
    public Option[] Devices { get; } = new[] { "CPU", "CUDA", "Vulkan" }.Select(x => new Option(x, SpeechGuide.Name(x))).ToArray();
    public string DeviceAdvice => SpeechGuide.Advice(SpeechDevice.Adapter.Name);
    public string ModelPurpose => SpeechGuide.Purpose(_flow.Engine.Requested);
    public string Comparison
    {
        get
        {
            var engine = _flow.Engine;
            if (!engine.IsModelInstalled) return "";
            var result = SpeechGuide.Compare(_settings.FlowSpeedTests ?? [], SpeechDevice.Machine(_settings), engine.ModelFileName);
            return result.Length == 0 ? "" : $"{SpeechDevice.Label(engine.ModelFileName)}   ·   {result}";
        }
    }
    public string DeviceStatus
    {
        get
        {
            var loaded = SpeechGuide.Device(SpeechDevice.Backend);
            if (loaded == null) return NeedsRuntime ? "Using the CPU until GPU support is installed." : "Selected for the next recording";
            return loaded == Device ? $"In use · {SpeechGuide.Name(loaded)}" :
                $"Still using {SpeechGuide.Name(loaded)}. Restart Island after switching. If it stays on CPU, check your graphics drivers.";
        }
    }
    public string TestDetails { get; private set; } = "";
    public string Hardware
    {
        get
        {
            var (name,bytes)=SpeechDevice.Adapter;
            string vram=bytes>0 ? $" · {bytes/1073741824d:0.#} GB reported VRAM" : "";
            return $"{SpeechDevice.Cpu}  ·  {SpeechDevice.Ram} GB available to runtime\n{name}{vram}\nRuntime · {SpeechDevice.Backend}    /    {(_flow.Economy ? "Battery optimization active" : "Standard power")}";
        }
    }
    public string ModelHeadline => SpeechDevice.Label(_flow.Engine.Requested).Replace(" · Q5", " · Compact");
    public string ModelDetail => $"{WhisperModelIntegrity.Size(_flow.Engine.Requested)/1000000d:N0} MB   ·   {(_flow.Engine.Multilingual || _flow.Engine.Requested.Contains("large") ? "Multilingual" : "English")}   ·   Local speech recognition";
    public string ModelHint => FlowModel=="Automatic" ? "Recommended for this device" : "Your selection";
    public bool Custom => FlowModel=="Custom";

    public string Device
    {
        get=>_settings.FlowBackend;
        set { if(value==null || value==Device)return; _settings.FlowBackend=value; _runtimeNote=""; UpdateSpeech(); }
    }
    private string _runtimeNote="";
    public string RuntimeNote => _runtimeNote!="" ? _runtimeNote : Device switch
    {
        "CPU"=>"Built in. Works without a graphics card.",
        "CUDA"=>"Requires NVIDIA drivers and CUDA libraries. Flow uses the CPU if unavailable.",
        _=>"Requires Vulkan drivers for AMD, Intel or NVIDIA. Flow uses the CPU if unavailable."
    };
    public bool NeedsRuntime => Device!="CPU" && !SpeechRuntime.Installed(Device);
    public string RuntimeLabel => _installing ? "Downloading…" : Device=="CUDA" ? "Install CUDA · 143 MB" : "Install Vulkan · 37 MB";
    public string CustomSize
    {
        get=>_settings.FlowModel switch { "Fast"=>"tiny","Accurate"=>"small", _=>_settings.FlowCustomSize };
        set { if(value==null || value==CustomSize)return; _settings.FlowQuantized=Quantized; _settings.FlowModel="Custom"; _settings.FlowCustomSize=value; UpdateSpeech(); }
    }
    public bool Quantized
    {
        get=>_settings.FlowModel is not ("Fast" or "Accurate") && _settings.FlowQuantized;
        set { if(value==Quantized)return; _settings.FlowCustomSize=CustomSize; _settings.FlowModel="Custom"; _settings.FlowQuantized=value; UpdateSpeech(); }
    }
    public bool PowerAware { get=>_settings.FlowPowerAware; set { if(PowerAware==value)return; _settings.FlowPowerAware=value; UpdateSpeech(); } }
    public bool RetrySpeech { get=>_settings.FlowRetry; set { _settings.FlowRetry=value; Save(); } }
    public bool Denoise { get=>_settings.FlowDenoise; set { _settings.FlowDenoise=value; Save(); } }
    public bool Context { get=>_settings.FlowContext; set { _settings.FlowContext=value; Save(); } }
    public bool AskBeforeEdit { get=>_settings.FlowAskBeforeEdit; set { _settings.FlowAskBeforeEdit=value; Save(); } }
    public bool Compare { get=>_settings.FlowCompare; set { _settings.FlowCompare=value; Save(); } }

    void UpdateSpeech()
    {
        _calibration?.Cancel();
        TestDetails = "";
        _report = DefaultReport;
        Save(true);
        Refresh();
    }
    void DownloadRequested()
    {
        var engine=_flow.Engine;
        string requested=engine.Requested;
        if (System.Windows.MessageBox.Show($"Download {SpeechDevice.Label(requested)} ({WhisperModelIntegrity.Size(requested)/1000000d:N0} MB) from Hugging Face? The model will stay on this device.",
            "Sutra Flow",MessageBoxButton.OKCancel,MessageBoxImage.Question)==MessageBoxResult.OK && engine.Requested==requested)
            _=engine.DownloadApprovedAsync(requested);
    }
    async void InstallRuntime()
    {
        if (_installing || !NeedsRuntime) return;
        var name=Device;
        _installing=true;
        RaisePropertyChanged(nameof(RuntimeLabel));
        try
        {
            await Task.Run(()=>SpeechRuntime.InstallAsync(name));
            if(name==Device) _runtimeNote="Installed and verified. Restart Island to load "+name+".";
        }
        catch(Exception) { if(name==Device) _runtimeNote="Installation failed. Check disk space and connectivity. CPU remains available."; }
        finally { _installing=false; Refresh(); }
    }
    public RelayCommand VoiceTestCommand { get; }
    public string TestSentence => SpeechCalibration.Sentence;
    private bool _testingVoice;
    internal void StopVoiceTest()
    {
        if (_testingVoice) _calibration?.Cancel();
    }

    async void Benchmark(bool personal)
    {
        if (_calibration!=null) { _calibration.Cancel(); return; }
        if (_flow.Busy) { _report="Finish dictation before testing."; RaisePropertyChanged(nameof(Report)); return; }
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        _calibration=stop;
        _testingVoice = personal;
        float[]? sample = null;
        TestDetails = "";
        _report="Measuring recognition speed, word errors and memory…";
        Refresh();
        try
        {
            var key=SpeechDevice.Key(_settings);
            if (personal)
            {
                _report = "Recording for 9 seconds. Read the sentence below now.";
                RaisePropertyChanged(nameof(Report));
                sample = await _flow.RecordCalibrationAsync(stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                _report = "Recording stopped. Comparing installed models on your voice…";
                RaisePropertyChanged(nameof(Report));
            }
            var result=await Task.Run(()=>SpeechCalibration.RunAsync(_flow.Engine,stop.Token,sample));
            stop.Token.ThrowIfCancellationRequested();
            if (key != SpeechDevice.Key(_settings)) return;
            var actual = SpeechGuide.Device(SpeechDevice.Backend);
            TestDetails = result.Report;
            if (actual == null || result.Tests.Count == 0)
            {
                _report = "Could not verify the processing device. No results saved.";
                return;
            }
            if (personal)
            {
                var winner = result.Tests.OrderBy(t => t.Error).ThenBy(t => t.Milliseconds).First();
                _report = $"On your recording · {SpeechDevice.Label(winner.File)} had the fewest word errors ({winner.Error:P0}) on {SpeechGuide.Name(actual)}. " +
                    (result.Tests.Count == 1 ? "Only one model is installed." : "Ties favor speed.") +
                    " This result applies to this sentence only. Your model is unchanged.";
                return;
            }
            var machine = SpeechDevice.Machine(_settings);
            _settings.FlowSpeedTests = (_settings.FlowSpeedTests ?? [])
                .Where(t => t != null && (t.Device != actual || t.Machine != machine))
                .Concat(result.Tests.Select(t => t with { Machine = machine })).TakeLast(108).ToList();
            var best = SpeechDevice.Label(SpeechDevice.FileFor(result.Best, _flow.Engine.Multilingual));
            _report = actual != Device
                ? $"Test ran on {SpeechGuide.Name(actual)}. Restart Island to try your selected device."
                : $"Best balance on this sample · {best} on {SpeechGuide.Name(actual)}";
            if (result.Tests.Count > 1)
            {
                var fastest = result.Tests.MinBy(t => t.Milliseconds)!;
                var accurate = result.Tests.MinBy(t => t.Error)!;
                var tied = result.Tests.Count(t => t.Error == accurate.Error);
                var accuracy = tied == result.Tests.Count ? "All models had the same word error rate." :
                    $"Fewest word errors · {SpeechDevice.Label(accurate.File)}" + (tied > 1 ? $" (tied with {tied - 1} more)" : "");
                _report += $"\nFastest model · {SpeechDevice.Label(fastest.File)}\n{accuracy}";
            }
            if (actual == Device && !_flow.Economy)
            {
                _settings.FlowCalibrated=result.Best;
                _settings.FlowCalibrationKey=key;
            }
            Save();
        }
        catch(OperationCanceledException) { _report="Benchmark stopped. Your previous recommendation is unchanged."; }
        catch(FlowException ex) { _report=ex.Message; }
        catch(Exception) { _report="Could not benchmark. Check the local speech model and Windows speech voices."; }
        finally
        {
            if (sample != null) Array.Clear(sample);
            _testingVoice = false;
            _calibration=null;
            Refresh();
        }
    }
}
