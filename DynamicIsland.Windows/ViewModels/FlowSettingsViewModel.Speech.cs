using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Services.Flow;
using DynamicIsland.Windows.Models;
using System.Windows;

namespace DynamicIsland.Windows.ViewModels;

public sealed partial class FlowSettingsViewModel
{
    public RelayCommand BenchmarkCommand { get; }
    public RelayCommand RuntimeCommand { get; }
    private CancellationTokenSource? _calibration;
    private bool _installing;
    private string _report="Compare installed models locally using a synthetic English phrase. No microphone or network required.";
    public string Report => _report;
    public bool Calibrating => _calibration != null;
    public bool AnimateBenchmark => Calibrating && _settings.AnimationIntensity != AnimationIntensity.Reduced;
    public bool AnimateSpeech => _settings.AnimationIntensity != AnimationIntensity.Reduced;
    public string RunLabel => Calibrating ? "Cancel test" : "Run benchmark";
    public string Hardware
    {
        get
        {
            var (name,bytes)=SpeechDevice.Adapter;
            string vram=bytes>0 ? $" · {bytes/1073741824d:0.#} GB reported VRAM" : "";
            return $"{SpeechDevice.Cpu}  ·  {SpeechDevice.Ram} GB available to runtime\n{name}{vram}\nRuntime · {SpeechDevice.Backend}    /    {(_flow.Economy ? "Battery optimization active" : "Standard power")}";
        }
    }
    public string ModelHeadline => SpeechDevice.Label(_flow.Engine.Requested);
    public string ModelDetail => $"{WhisperModelIntegrity.Size(_flow.Engine.Requested)/1000000d:N0} MB   ·   {(_flow.Engine.Multilingual || _flow.Engine.Requested.Contains("large") ? "Multilingual" : "English")}   ·   Local speech recognition";
    public string ModelHint => FlowModel=="Automatic" ? "Recommended for this device" : "Your selection";
    public bool Custom => FlowModel=="Custom";
    public string[] CustomSizes { get; }=["tiny","base","small","medium","large-v3-turbo","large-v3"];
    public string[] Backends { get; }=["CPU","Vulkan","CUDA"];
    public string Device
    {
        get=>_settings.FlowBackend;
        set { if(value==null || value==Device)return; _settings.FlowBackend=value; _runtimeNote=""; UpdateSpeech(); }
    }
    private string _runtimeNote="";
    public string RuntimeNote => _runtimeNote!="" ? _runtimeNote : Device switch
    {
        "CPU"=>"Built in. Restart Island after switching runtimes.",
        "CUDA"=>"NVIDIA · Requires compatible CUDA libraries and drivers. CPU fallback if unavailable. Restart after installation.",
        _=>"Intel, AMD or NVIDIA · Requires a Vulkan driver. CPU fallback if unavailable. Restart after installation."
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
    public bool VoiceGpt { get=>_settings.FlowAskGpt; set { _settings.FlowAskGpt=value; Save(); } }
    public bool AutoSendGpt { get=>_settings.AskGptAutoSend; set { _settings.AskGptAutoSend=value; Save(); } }
    public bool Compare { get=>_settings.FlowCompare; set { _settings.FlowCompare=value; Save(); } }

    void UpdateSpeech()
    {
        _calibration?.Cancel();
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
    async void Benchmark()
    {
        if (_calibration!=null) { _calibration.Cancel(); return; }
        if (_flow.Busy) { _report="Finish dictation before testing."; RaisePropertyChanged(nameof(Report)); return; }
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        _calibration=stop;
        _report="Measuring recognition speed, word errors and memory…";
        Refresh();
        try
        {
            var key=SpeechDevice.Key(_settings);
            var result=await Task.Run(()=>SpeechCalibration.RunAsync(_flow.Engine,stop.Token));
            stop.Token.ThrowIfCancellationRequested();
            _report=result.Report;
            if (key==SpeechDevice.Key(_settings) && !_flow.Economy)
            {
                _settings.FlowCalibrated=result.Best;
                _settings.FlowCalibrationKey=key;
                Save();
            }
        }
        catch(OperationCanceledException) { _report="Benchmark stopped. Your previous recommendation is unchanged."; }
        catch(FlowException ex) { _report=ex.Message; }
        catch(Exception) { _report="Could not benchmark. Check the local speech model and Windows speech voices."; }
        finally { _calibration=null; Refresh(); }
    }
}
