using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.ViewModels;

public sealed record QuoteItem(string Text, string Author)
{
    // Keep ordinary entries readable by earlier releases. Escape literal pipes in the text.
    public string Serialize() => Text.Replace("|", @"\|") + (Author.Length == 0 ? "" : " | " + Author);

    public static QuoteItem Parse(string line)
    {
        int split = 0;
        while ((split = line.IndexOf('|', split)) >= 0)
        {
            if (split == 0 || line[split-1] != '\\') break;
            split++;
        }
        var text = split < 0 ? line : line[..split];
        return new(text.Trim().Replace(@"\|","|"), split < 0 ? "" : line[(split+1)..].Trim());
    }
}

/// <summary>All times are monotonic. Timed slots never queue behind another activity or a reader.</summary>
internal sealed class QuotePresentation
{
    private string _source = "";
    private QuotePlacement _placement;
    private QuoteRotation _rotation;
    private QuoteItem[] _items = [];
    private int _index, _nextIndex, _displaySeconds;
    private TimeSpan _interval;
    private TimeSpan? _nextSlot, _hideAt, _heldTime;
    private bool _dismissed;
    public bool Enabled => _placement != QuotePlacement.Off && _items.Length > 0;
    public QuoteItem? Current => Enabled ? _items[_index] : null;
    public bool Visible { get; private set; }
    public TimeSpan? NextDeadline => _hideAt is { } hide && hide < _nextSlot ? hide : _nextSlot;

    public void Configure(TimeSpan now, string? source, QuotePlacement placement, QuoteRotation rotation, int displaySeconds)
    {
        _displaySeconds = QuoteOptions.NormalizeDisplaySeconds(displaySeconds);
        source ??= "";
        if (_source == source && _placement == placement && _rotation == rotation) return;
        if (_source != source)
        {
            _source = source;
            _items = source.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(QuoteItem.Parse).Where(item => item.Text.Length > 0).ToArray();
        }
        _placement = placement;
        _rotation = rotation;
        _index = _nextIndex = 0;
        _dismissed = false;
        Hide();
        _interval = TimeSpan.FromMinutes(rotation switch
        {
            QuoteRotation.EveryMinute => 1,
            QuoteRotation.Every5Minutes => 5,
            QuoteRotation.Every15Minutes => 15,
            QuoteRotation.Every30Minutes => 30,
            QuoteRotation.EveryHour => 60,
            _ => 0
        });
        _nextSlot = Enabled && _interval > TimeSpan.Zero ? now + _interval : null;
    }

    public void Update(TimeSpan now, bool expanded, bool blocked, bool modeChanged = false, bool interacting = false)
    {
        if (!Enabled) return;
        if (modeChanged) _dismissed = false;
        var available = !blocked && (_placement == QuotePlacement.Both ||
            _placement == (expanded ? QuotePlacement.Expanded : QuotePlacement.Compact));

        // Preserve the two explicit persistent modes. EveryExpand can advance a compact-only quote too.
        if (_interval == TimeSpan.Zero)
        {
            if (modeChanged && expanded && !blocked && _rotation == QuoteRotation.EveryExpand)
                _index = (_index + 1) % _items.Length;
            Visible = available && !_dismissed;
            return;
        }

        if (!available || now >= _hideAt) Hide();
        if (_nextSlot is not { } slot || now < slot) return;
        // Advance in one operation after sleep, without replaying missed rotations.
        _nextSlot = slot + _interval * (1 + (now - slot).Ticks / _interval.Ticks);
        if (!available || interacting || Visible || now - slot >= _interval) return;
        _index = _nextIndex;
        _nextIndex = (_index + 1) % _items.Length;
        Visible = true;
        _hideAt = now + ReadingTime(_items[_index].Text, _displaySeconds);
    }

    internal static TimeSpan ReadingTime(string text, int seconds)
    {
        var fixedTime = QuoteOptions.NormalizeDisplaySeconds(seconds);
        if (fixedTime != 0) return TimeSpan.FromSeconds(fixedTime);
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        // Roughly 180 words/minute with a second to orient to the new text.
        return TimeSpan.FromSeconds(Math.Clamp(1 + (words + 2) / 3, 5, 10));
    }

    public void SetReading(TimeSpan now, bool reading)
    {
        if (!Visible) return;
        if (reading && _hideAt is { } hide)
        {
            if (now >= hide) { Hide(); return; }
            _heldTime = hide - now;
            _hideAt = null;
        }
        else if (!reading && _heldTime is { } remaining)
        {
            _hideAt = now + remaining;
            _heldTime = null;
        }
    }

    public void Dismiss()
    {
        if (!Visible) return;
        _dismissed = true;
        Hide();
    }

    private void Hide()
    {
        Visible = false;
        _hideAt = _heldTime = null;
    }
}
