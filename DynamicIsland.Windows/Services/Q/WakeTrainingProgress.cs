namespace DynamicIsland.Windows.Services.Q;

public enum WakeTrainingStage { Idle, Preparing, Listening, Checking, Accepted, Retry, Saving, Complete, Canceled, Failed }

/// <summary>One bounded history of normalized meter events per prompt. Never accepts audio samples.</summary>
internal sealed class WakeTrainingMeter : IDisposable
{
    internal const int Bars = 24;
    private readonly float[] _levels = new float[128];
    private readonly float[] _live = new float[Bars];
    private int _next, _count;
    private bool _closed;

    public void Update(float level)
    {
        lock (_levels)
        {
            if (_closed) return;
            _levels[_next] = float.IsFinite(level) ? Math.Clamp(level, 0f, 1f) : 0f;
            _next = (_next + 1) % _levels.Length;
            _count = Math.Min(_count + 1, _levels.Length);
        }
    }

    public float Read(bool reducedMotion)
    {
        lock (_levels)
            return _closed || reducedMotion || _count == 0 ? 0 : _levels[(_next + _levels.Length - 1) % _levels.Length];
    }

    // Show recent input while speaking. When accepted, compress the phrase into 24 peak levels.
    public float[] Trace(bool live)
    {
        lock (_levels)
        {
            if (_count == 0 || (_closed && live)) return [];
            float At(int i) => _levels[(_next + _levels.Length - _count + i) % _levels.Length];
            int first = live ? Math.Max(0, _count - Bars) : 0, end = _count;
            if (!live)
            {
                while (first < end && At(first) < .025f) first++;
                while (end > first && At(end - 1) < .025f) end--;
            }
            if (first == end) return [];
            var bars = live ? _live : new float[Bars];
            if (live) Array.Clear(bars);
            for (var i = first; i < end; i++)
            {
                int index = live ? Bars - end + i : (i - first) * Bars / (end - first);
                bars[index] = Math.Max(bars[index], At(i));
            }
            return bars;
        }
    }

    public void Stop()
    {
        lock (_levels)
        {
            _closed = true;
            Array.Clear(_live);
        }
    }

    public void Dispose()
    {
        lock (_levels)
        {
            _closed = true;
            Array.Clear(_live);
            Array.Clear(_levels);
            _count = 0;
        }
    }
}

internal sealed record WakeTrainingProgress(WakeTrainingStage Stage, int AcceptedCount, string Message,
    WakeTrainingMeter? Meter = null)
{
    internal float[][] SelectedTraces { get; init; } = [];

    public static float[][] DisplayTraces(WakeTrainingProgress? progress, bool reducedMotion)
    {
        var rows = new float[WakeDetectionPolicy.RequiredSamples][];
        Array.Fill(rows, Array.Empty<float>());
        if (progress is null) return rows;
        Array.Copy(progress.SelectedTraces, rows, progress.SelectedTraces.Length);
        if (!reducedMotion && progress is { Stage: WakeTrainingStage.Listening, Meter: { } meter }
            && progress.AcceptedCount < rows.Length)
            rows[progress.AcceptedCount] = meter.Trace(live: true);
        return rows;
    }

    public static WakeTrainingProgress Listening(int count, WakeTrainingMeter meter) =>
        new(WakeTrainingStage.Listening, count, $"Example {count + 1} of 5 — say “Hey Sutra”, then pause.", meter);

    public static WakeTrainingProgress Checking(int count) =>
        new(WakeTrainingStage.Checking, count, $"Checking example {count + 1} of 5…");

    public static WakeTrainingProgress Retry(int count, string message) => new(WakeTrainingStage.Retry, count, message);

    // A better match can replace a prior candidate without increasing the number of matching examples.
    public static WakeTrainingProgress AfterExample(int previousCount, WakeTrainingUpdate update) =>
        update.AcceptedCount > previousCount
            ? new(WakeTrainingStage.Accepted, update.AcceptedCount, $"Example {update.AcceptedCount} of 5 captured.")
            : Retry(update.AcceptedCount, $"Keeping {update.AcceptedCount} of 5 matching examples. Repeat “Hey Sutra” after the next prompt.");

    internal sealed class Messages(IProgress<string> target) : IProgress<WakeTrainingProgress>
    {
        public void Report(WakeTrainingProgress value) => target.Report(value.Message);
    }
}
