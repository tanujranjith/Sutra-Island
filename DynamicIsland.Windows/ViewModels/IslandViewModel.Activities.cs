using System.Windows.Input;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;

namespace DynamicIsland.Windows.ViewModels;

public sealed partial class IslandViewModel
{
    private bool _timerEditorOpen;
    public bool TimerEditorOpen
    {
        get => _timerEditorOpen;
        set
        {
            if (!SetProperty(ref _timerEditorOpen, value)) return;
            SyncVisualizerTicker();
            RaiseMany(nameof(ShowTimerOrb), nameof(ShowQSurface));
            PumpNotifications();
        }
    }
    private bool _interactionProtected;
    public bool InteractionProtected
    {
        get => _interactionProtected;
        set { if (SetProperty(ref _interactionProtected, value)) { RaisePropertyChanged(nameof(ShowBanner)); RaisePropertyChanged(nameof(ShowNotification)); PumpNotifications(); } }
    }
    // Focus/capture defers incoming banners, but must not hide the banner receiving
    // that focus. Otherwise clicking X removes its own hit target before dismissal.
    internal bool SuppressOrdinaryBanners => TimerEditorOpen || IsQActive || HasUrgentAlert;
    public bool DeferOrdinaryBanners => InteractionProtected || SuppressOrdinaryBanners;
    internal TimerState? ActiveTimer(Guid id) => _timerAlarmService.State.Timers
        .FirstOrDefault(timer => timer.Id == id && timer.Phase is TimerPhase.Running or TimerPhase.Paused);
    internal TimeSpan TimerRemainingFor(TimerState timer) => _timerAlarmService.Remaining(timer);
    internal void ToggleTimer(Guid id)
    {
        if (ActiveTimer(id) is not { } timer) return;
        if (timer.Phase == TimerPhase.Paused) _timerAlarmService.ResumeTimer(id);
        else _timerAlarmService.PauseTimer(id);
    }
    internal void ExtendTimer(Guid id) => _timerAlarmService.AddMinute(id);
    internal void CancelTimer(Guid id) => _timerAlarmService.CancelTimer(id);

    public TimerState? DisplayTimer => _timerAlarmService.DisplayTimer(Settings.PinnedActivity == IslandActivity.Timer ? Settings.PinnedTimerId : null);
    internal string PinnedGlanceTimerText => DisplayTimer is { } timer
        ? $"Timer  {TimerAlarmService.FormatDuration(_timerAlarmService.Remaining(timer))}" : "No active timer";
    public string TimerOrbGlyph => DisplayTimer?.Phase == TimerPhase.Paused ? "\uE768" : "\uE916";
    public string TimerOrbTooltip => DisplayTimer?.Phase == TimerPhase.Paused ? "Paused timer" : "Running timer";
    private TimerState PrimaryTimer => _timerAlarmService.State.Timers.FirstOrDefault(t => t.Phase == TimerPhase.Completed && !t.CompletionAcknowledged) ?? DisplayTimer ?? _timerAlarmService.State.Timer;
    private AlarmState PrimaryAlarm => _timerAlarmService.State.Alarms.FirstOrDefault(a => a.Phase == AlarmPhase.Ringing)
        ?? _timerAlarmService.State.Alarms.Where(a => a.Phase is AlarmPhase.Scheduled or AlarmPhase.Snoozed).OrderBy(a => a.SnoozeUntil ?? a.TargetAt).FirstOrDefault() ?? _timerAlarmService.State.Alarm;
    public int RunningTimerCount => _timerAlarmService.State.Timers.Count(t => t.Phase == TimerPhase.Running);
    public string TimerCountText => RunningTimerCount > 1 ? RunningTimerCount.ToString() : "";
    public bool HasUrgentAlert => _timerAlarmService.State.Alarms.Any(a => a.Phase == AlarmPhase.Ringing) || _timerAlarmService.State.Timers.Any(t => t.Phase == TimerPhase.Completed && !t.CompletionAcknowledged);
    internal AlarmState? RingingAlarm => _timerAlarmService.State.Alarms.FirstOrDefault(a => a.Phase == AlarmPhase.Ringing);

    internal bool RespondToAlarm(Guid id, int minutes)
    {
        if (RingingAlarm?.Id != id) return false;
        if (minutes == 0) _timerAlarmService.DismissAlarm(id);
        else _timerAlarmService.SnoozeAlarm(id, minutes);
        return true;
    }

    public bool CanSnoozeUrgent => _timerAlarmService.State.Alarms.Any(a => a.Phase == AlarmPhase.Ringing);
    public string UrgentAlertText => string.Join(" · ",
        _timerAlarmService.State.Alarms.Where(a => a.Phase == AlarmPhase.Ringing).Select(a => "Alarm: " + (string.IsNullOrWhiteSpace(a.Label) ? $"{a.Hour:00}:{a.Minute:00}" : a.Label))
        .Concat(_timerAlarmService.State.Timers.Where(t => t.Phase == TimerPhase.Completed && !t.CompletionAcknowledged).Select(t => "Done: " + TimerEngine.TimerLabel(t))));
    public string ActivityPinText => Settings.PinnedActivity switch { IslandActivity.Media => "Pinned: media", IslandActivity.Timer => "Pinned: timer", _ => "Activity: automatic" };
    public ICommand PinMediaCommand => new RelayCommand(() => SetPin(IslandActivity.Media, null));
    public ICommand PinTimerCommand => new RelayCommand(() => { if (_timerAlarmService.State.Timers.Count > 0) SetPin(IslandActivity.Timer, _timerAlarmService.State.Timer.Id); });
    public ICommand UnpinActivityCommand => new RelayCommand(() => SetPin(IslandActivity.None, null));
    public ICommand DismissUrgentCommand => new RelayCommand(() =>
    {
        if (_timerAlarmService.State.Alarms.FirstOrDefault(a => a.Phase == AlarmPhase.Ringing) is { } a) _timerAlarmService.DismissAlarm(a.Id);
        else if (_timerAlarmService.State.Timers.FirstOrDefault(t => t.Phase == TimerPhase.Completed && !t.CompletionAcknowledged) is { } t) _timerAlarmService.AcknowledgeTimer(t.Id);
    });
    public ICommand SnoozeUrgentCommand => new RelayCommand(() => { if (_timerAlarmService.State.Alarms.FirstOrDefault(a => a.Phase == AlarmPhase.Ringing) is { } a) _timerAlarmService.SnoozeAlarm(a.Id, 5); });
    private void SetPin(IslandActivity activity, Guid? timerId)
    {
        Settings.PinnedActivity = activity; Settings.PinnedTimerId = timerId;
        _ = PersistSettingsAsync(); RefreshActivities();
    }
    private void RefreshActivities()
    {
        if (Settings.PinnedActivity == IslandActivity.Timer && !_timerAlarmService.State.Timers.Any(t => t.Id == Settings.PinnedTimerId))
        { Settings.PinnedActivity = IslandActivity.None; Settings.PinnedTimerId = null; _ = PersistSettingsAsync(); }
        RaiseMany(nameof(PrimaryActivity), nameof(HasUrgentAlert), nameof(UrgentAlertText), nameof(CanSnoozeUrgent), nameof(TimerCountText), nameof(TimerOrbGlyph), nameof(TimerOrbTooltip), nameof(ActivityPinText),
            nameof(ShowBanner), nameof(ShowNotification), nameof(ShowCompactLockFeedback), nameof(ShowTimerOrb), nameof(TimerText), nameof(TimerRemainingProgress), nameof(CompactPrimaryText), nameof(CompactSecondaryText));
    }
}
