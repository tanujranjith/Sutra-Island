namespace DynamicIsland.Windows.Services.Q;

public enum WakeTrainingStage { Idle, Preparing, Listening, Checking, Accepted, Retry, Saving, Complete, Canceled, Failed }

/// <summary>Only the current input level crosses the audio thread boundary. Each prompt gets a fresh meter.</summary>
internal sealed class WakeTrainingMeter : IDisposable
{
    private volatile float _level;
    private volatile bool _closed;

    public void Update(float level) => _level = float.IsFinite(level) ? Math.Clamp(level, 0f, 1f) : 0f;
    public float Read(bool reducedMotion) => _closed || reducedMotion ? 0f : _level;

    // Queued driver callbacks may still write a final frame. A closed meter always reads zero.
    public void Dispose() => _closed = true;
}

internal sealed record WakeTrainingProgress(WakeTrainingStage Stage, int AcceptedCount, string Message,
    WakeTrainingMeter? Meter = null)
{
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
