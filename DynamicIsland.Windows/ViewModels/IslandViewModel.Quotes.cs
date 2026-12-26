using System.ComponentModel;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.ViewModels;

public sealed partial class IslandViewModel
{
    private readonly QuotePresentation _quotes = new();
    private readonly DispatcherTimer _quoteTimer = new();
    private TimeSpan? _armedQuoteDeadline;
    private bool _quoteObscured;
    private (QuoteItem? Item, bool Compact, bool Expanded) _lastQuote;
    private static TimeSpan QuoteNow => TimeSpan.FromMilliseconds(Environment.TickCount64);

    public bool ShowQuotes => _quotes.Enabled;
    // IsExpanded notifies the window synchronously, before the timer state is refreshed.
    public bool ShowQuoteInCompact => _quotes.Visible && IsCompact
        && Settings.QuotePlacement is QuotePlacement.Compact or QuotePlacement.Both;
    public bool ShowQuoteInExpanded => _quotes.Visible && IsExpanded
        && Settings.QuotePlacement is QuotePlacement.Expanded or QuotePlacement.Both;
    public string QuoteText => _quotes.Current?.Text ?? "";
    public string QuoteAuthor => _quotes.Current?.Author ?? "";
    public string QuoteAuthorDisplay => QuoteAuthor.Length > 0 ? "— " + QuoteAuthor : string.Empty;
    public bool ShowQuoteAuthor => QuoteAuthor.Length > 0;
    public double QuoteTextFontSize => Scaled(Settings.QuoteSize, 13);
    public double QuoteAuthorFontSize => Scaled(Settings.QuoteSize, 10);

    private void ConfigureQuotes()
    {
        if (_disposed) return;
        var enabled = ShowQuotes;
        _quotes.Configure(QuoteNow, Settings.QuotesText, Settings.QuotePlacement, Settings.QuoteRotation, Settings.QuoteDisplaySeconds);
        if (enabled != ShowQuotes)
        {
            if (ShowQuotes) PropertyChanged += OnQuoteActivityChanged;
            else PropertyChanged -= OnQuoteActivityChanged;
            RaisePropertyChanged(nameof(ShowQuotes));
        }
        UpdateQuote();
    }

    // Match existing activity notifications instead of polling at the animation or clock rate.
    private void OnQuoteActivityChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IsQActive) or nameof(VoiceBusy) or nameof(CompactVoiceActive)
            or nameof(VoiceStatus) or nameof(TimerEditorOpen) or nameof(HasUrgentAlert)
            or nameof(ShowBanner) or nameof(FocusModeEnabled) or nameof(ShowPrivacyInUse))
            UpdateQuote();
    }

    private void UpdateQuote(bool modeChanged = false)
    {
        if (_disposed) return;
        var blocked = ShowQuotes && (_quoteObscured || !VisualizerSurfaceVisible || FocusModeEnabled
            || IsQActive || VoiceBusy || CompactVoiceActive || _wakeTraining || TimerEditorOpen
            || HasUrgentAlert || ShowBanner || ShowPrivacyInUse
            || _timerAlarmService.State.Timers.Any(t => t.Phase is TimerPhase.Running or TimerPhase.Paused)
            || _timerAlarmService.State.Alarms.Any(a => a.Phase == AlarmPhase.Snoozed));
        _quotes.Update(QuoteNow, IsExpanded, blocked, modeChanged, InteractionProtected);
        PublishQuote();
    }

    public void SetQuoteObscured(bool obscured)
    {
        if (_quoteObscured == obscured || _disposed) return;
        _quoteObscured = obscured;
        UpdateQuote();
    }

    public void SetQuoteReading(bool reading)
    {
        if (_disposed || !_quotes.Visible) return;
        _quotes.SetReading(QuoteNow, reading);
        PublishQuote();
    }

    public void DismissQuote()
    {
        if (_disposed || !_quotes.Visible) return;
        _quotes.Dismiss();
        PublishQuote();
    }

    private void OnQuoteTimer(object? sender, EventArgs e)
    {
        _quoteTimer.Stop();
        _armedQuoteDeadline = null;
        UpdateQuote();
    }

    private void PublishQuote()
    {
        // One one-shot dispatcher wakeup for the earlier of the rotation and dismissal.
        if (_armedQuoteDeadline != _quotes.NextDeadline)
        {
            _quoteTimer.Stop();
            _armedQuoteDeadline = _quotes.NextDeadline;
            if (_armedQuoteDeadline is { } deadline)
            {
                _quoteTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, (deadline - QuoteNow).TotalMilliseconds));
                _quoteTimer.Start();
            }
        }
        var previous = _lastQuote;
        _lastQuote = (_quotes.Current, ShowQuoteInCompact, ShowQuoteInExpanded);
        if (previous.Item != _lastQuote.Item)
            RaiseMany(nameof(QuoteText), nameof(QuoteAuthor), nameof(QuoteAuthorDisplay), nameof(ShowQuoteAuthor));
        if (previous.Compact != _lastQuote.Compact) RaisePropertyChanged(nameof(ShowQuoteInCompact));
        if (previous.Expanded != _lastQuote.Expanded) RaisePropertyChanged(nameof(ShowQuoteInExpanded));
    }
}
