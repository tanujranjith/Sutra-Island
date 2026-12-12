using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Infrastructure;

namespace DynamicIsland.Windows.Views;

public partial class AssistantReplyView
{
    public static readonly DependencyProperty TypingStateProperty = DependencyProperty.Register(
        nameof(TypingState), typeof(QRunState), typeof(AssistantReplyView), new PropertyMetadata(QRunState.Idle, TypingStateChanged));
    public QRunState TypingState { get => (QRunState)GetValue(TypingStateProperty); set => SetValue(TypingStateProperty, value); }

    private TimeSpan? _lastTypingFrame;
    private double _characterRemainder;
    private string _typingText = "";
    private int _visibleLength;
    private double _charactersPerSecond;
    private bool _liveReply;
    private bool IsTyping { get; set; }
    internal string DisplayedText => IsTyping ? _typingText[.._visibleLength] : Text ?? "";

    private static void TypingStateChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var view = (AssistantReplyView)sender;
        var state = (QRunState)e.NewValue;
        if (state != QRunState.Complete)
            view._liveReply = state is QRunState.Thinking or QRunState.Streaming;
        if (state == QRunState.Thinking)
        {
            view._typingText = "";
            view._visibleLength = 0;
        }
        if (view.Answer is not null) view.InvalidateCitations();
    }

    private void PresentReply()
    {
        var math = GetMathDocument();
        var target = math.Formulas.Count > 0 ? math.Text : Text ?? "";
        var animate = _liveReply && TypingState is (QRunState.Streaming or QRunState.Complete)
            && IsLoaded && IsVisible && !ReducedMotion && !string.IsNullOrEmpty(RawText);
        // Formatting can replace an earlier prefix as a Markdown or math delimiter arrives.
        // Keep already-read content in place rather than replaying the whole reply.
        if (!animate || !target.AsSpan().StartsWith(_typingText.AsSpan(0, _visibleLength), StringComparison.Ordinal))
            _visibleLength = target.Length;
        _typingText = target;
        var remaining = target.Length - _visibleLength;
        if (remaining == 0) StopTyping();
        else
        {
            // A text panel should keep pace with incoming chunks. Once generation has
            // finished, settle the remaining characters without a second long wait.
            var catchUpSeconds = TypingState == QRunState.Complete ? .38 : .72;
            _charactersPerSecond = Math.Max(_charactersPerSecond, Math.Max(
                1 / CompactVoiceTimings.PerCharacter.TotalSeconds, remaining / catchUpSeconds));
            if (!IsTyping)
            {
                IsTyping = true;
                CompositionTarget.Rendering += OnTypingFrame;
                AdvanceTyping(1);
            }
        }
        RenderCitations();
        UpdateCaret();
    }

    private void OnTypingFrame(object? sender, EventArgs e)
    {
        if (!IsTyping) return;
        var now = ((RenderingEventArgs)e).RenderingTime;
        var elapsed = now - (_lastTypingFrame ?? now);
        _lastTypingFrame = now;
        // Preserve fractional characters across frames, and avoid a jump after a stalled frame.
        _characterRemainder += Math.Clamp(elapsed.TotalSeconds, 0, 0.064) * _charactersPerSecond;
        int budget = (int)_characterRemainder;
        if (budget < 1) return;
        _characterRemainder -= budget;
        int previousLength = _visibleLength;
        AdvanceTyping(budget);
        RenderCitations(previousLength);
        if (!IsTyping) UpdateCaret();
    }

    private void AdvanceTyping(int budget)
    {
        int end = _visibleLength + Math.Min(budget, _typingText.Length - _visibleLength);
        while (_visibleLength < end)
            _visibleLength += StringInfo.GetNextTextElementLength(_typingText.AsSpan(_visibleLength));
        if (_visibleLength == _typingText.Length) StopTyping();
    }

    private void StopTyping()
    {
        if (IsTyping) CompositionTarget.Rendering -= OnTypingFrame;
        IsTyping = false;
        _lastTypingFrame = null;
        _characterRemainder = 0;
        _charactersPerSecond = 0;
        _visibleLength = _typingText.Length;
    }
}
