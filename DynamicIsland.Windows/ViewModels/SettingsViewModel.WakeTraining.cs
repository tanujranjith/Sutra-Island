using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services.Q;
using Stage = DynamicIsland.Windows.Services.Q.WakeTrainingStage;
using DynamicIsland.Windows.Infrastructure;

namespace DynamicIsland.Windows.ViewModels;

public sealed partial class SettingsViewModel
{
    private IslandViewModel? _wakeTrainingHost;
    private CancellationTokenSource? _wakeTrainingCancellation;
    private WakeTrainingProgress? _wakeTrainingProgress;
    private readonly DispatcherTimer _wakeTrainingTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private double _wakeTrainingLevel;
    private float[][] _wakeTrainingTraces = WakeTrainingProgress.DisplayTraces(null, false);
    public float[][] WakeTrainingTraces { get => _wakeTrainingTraces; private set => SetProperty(ref _wakeTrainingTraces, value); }
    private bool _wakeTrainingCanceledByUser;
    public double WakeConfidenceThreshold
    {
        get => _settings.WakeConfidenceThreshold;
        set => Set(v => _settings.WakeConfidenceThreshold = Math.Clamp(double.IsFinite(v) ? v : .86, .80, .97), value);
    }
    public double WakeCooldownSeconds
    {
        get => _settings.WakeCooldownSeconds;
        set => Set(v => _settings.WakeCooldownSeconds = Math.Clamp(double.IsFinite(v) ? v : 4, 1, 15), value);
    }
    public bool WakeRequireTraining
    {
        get => _settings.WakeRequireTraining;
        set => Set(v => _settings.WakeRequireTraining = v, value);
    }
    public bool IsWakeTraining => _wakeTrainingCancellation is not null;
    public WakeTrainingStage WakeTrainingStage => _wakeTrainingProgress?.Stage
        ?? (_settings.WakeVoiceProfile?.IsValid == true ? Stage.Complete : Stage.Idle);
    public bool WakeTrainingComplete => !IsWakeTraining && WakeTrainingStage == Stage.Complete && _settings.WakeVoiceProfile?.IsValid == true;
    public bool WakeTrainingListening => WakeTrainingStage == Stage.Listening && _wakeTrainingCancellation?.IsCancellationRequested == false;
    public bool WakeTrainingRetry => WakeTrainingStage == Stage.Retry;
    public int WakeTrainingAcceptedCount => _wakeTrainingProgress?.AcceptedCount
        ?? (WakeTrainingComplete ? _settings.WakeVoiceProfile!.SampleCount : 0);
    public double WakeTrainingLevel { get => _wakeTrainingLevel; private set => SetProperty(ref _wakeTrainingLevel, value); }
    public string WakeTrainingStatus => _wakeTrainingProgress?.Message
        ?? (_settings.WakeVoiceProfile?.IsValid == true
            ? $"Trained with {_settings.WakeVoiceProfile.SampleCount} examples. You can retrain if your microphone or surroundings change."
            : "No voice training yet. Say “Hey Sutra” five times. Sutra keeps each match, so you only repeat examples that sound different.");
    public RelayCommand TrainWakeCommand { get; private set; } = null!;
    public RelayCommand CancelWakeTrainingCommand { get; private set; } = null!;
    public RelayCommand ResetWakeTrainingCommand { get; private set; } = null!;

    private void InitializeWakeTrainingCommands()
    {
        _wakeTrainingTimer.Tick += (_, _) => RefreshWakeTrainingMeter();
        TrainWakeCommand = new RelayCommand(() => _ = TrainWakePhraseAsync(), () => !IsWakeTraining && _wakeTrainingHost is not null);
        CancelWakeTrainingCommand = new RelayCommand(CancelWakeTraining, () => IsWakeTraining);
        ResetWakeTrainingCommand = new RelayCommand(() => _ = ResetWakeTrainingAsync(),
            () => !IsWakeTraining && _settings.WakeVoiceProfile is not null);
    }
    public void AttachWakeTraining(IslandViewModel host)
    {
        _wakeTrainingHost = host;
        RefreshWakeTraining();
    }
    public void CancelWakeTraining()
    {
        if (_wakeTrainingCancellation is null) return;
        _wakeTrainingCanceledByUser = true;
        _wakeTrainingCancellation.Cancel();
        RefreshWakeTraining();
    }
    private void ResetWakeTrainingProgress()
    {
        // A settings import or reset supersedes any in-flight enrollment.
        _wakeTrainingCancellation?.Cancel();
        _wakeTrainingProgress = null;
    }
    private void RefreshWakeTrainingMeter()
    {
        var reduced = _settings.AnimationIntensity == AnimationIntensity.Reduced;
        var meter = WakeTrainingListening ? _wakeTrainingProgress?.Meter : null;
        _wakeTrainingTimer.IsEnabled = meter is not null && !reduced;
        WakeTrainingLevel = meter?.Read(reduced) ?? 0;
        var progress = _wakeTrainingCancellation?.IsCancellationRequested == false ? _wakeTrainingProgress : null;
        WakeTrainingTraces = WakeTrainingProgress.DisplayTraces(progress, reduced);
    }
    private void RefreshWakeTraining()
    {
        RefreshWakeTrainingMeter();
        RaisePropertyChanged(nameof(IsWakeTraining));
        RaisePropertyChanged(nameof(WakeTrainingStage));
        RaisePropertyChanged(nameof(WakeTrainingListening));
        RaisePropertyChanged(nameof(WakeTrainingRetry));
        RaisePropertyChanged(nameof(WakeTrainingAcceptedCount));
        RaisePropertyChanged(nameof(WakeTrainingComplete));
        RaisePropertyChanged(nameof(WakeTrainingStatus));
        TrainWakeCommand.RaiseCanExecuteChanged();
        CancelWakeTrainingCommand.RaiseCanExecuteChanged();
        ResetWakeTrainingCommand.RaiseCanExecuteChanged();
    }
    private async Task TrainWakePhraseAsync()
    {
        if (IsWakeTraining || _wakeTrainingHost is null) return;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        _wakeTrainingCancellation = cancellation;
        _wakeTrainingCanceledByUser = false;
        _wakeTrainingProgress = new(Stage.Preparing, 0, "Preparing microphone…");
        RefreshWakeTraining();
        var progress = new Progress<WakeTrainingProgress>(update =>
        {
            // Progress posts to the dispatcher. A canceled, closed or superseded run must never redraw the meter.
            if (!ReferenceEquals(_wakeTrainingCancellation, cancellation) || cancellation.IsCancellationRequested) return;
            _wakeTrainingProgress = update;
            RefreshWakeTraining();
        });
        try
        {
            await _wakeTrainingHost.TrainWakeWithProgressAsync(progress, cancellation.Token);
            if (_wakeTrainingProgress is not null)
                _wakeTrainingProgress = new(Stage.Complete, WakeDetectionPolicy.RequiredSamples,
                    "Training complete. Your five examples are saved on this PC. Say “Hey Sutra” on its own, wait for the dots, then ask your question. Wake listening follows the switch above.");
        }
        catch (OperationCanceledException)
        {
            if (_wakeTrainingProgress is not null)
                _wakeTrainingProgress = new(Stage.Canceled, 0, _wakeTrainingCanceledByUser
                    ? "Training canceled. Your previous voice training is unchanged."
                    : "Training reached its time limit. Your previous voice training is unchanged. Choose Train my wake phrase to try again.");
        }
        catch (Exception ex)
        {
            if (_wakeTrainingProgress is not null)
                _wakeTrainingProgress = new(Stage.Failed, 0, "Training could not finish: " + ex.Message);
        }
        finally
        {
            _wakeTrainingCancellation = null;
            RefreshWakeTraining();
        }
    }
    private async Task ResetWakeTrainingAsync()
    {
        if (IsWakeTraining) return;
        _settings.WakeVoiceProfile = null;
        _wakeTrainingProgress = new(Stage.Idle, 0, "Voice training removed. Stricter default wake checks remain active.");
        await SaveAsync();
        RefreshWakeTraining();
    }
}
