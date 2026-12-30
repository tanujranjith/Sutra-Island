using DynamicIsland.Windows.Services.Q;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class WakeTrainingTraceTests
{
    private static double[] Features(double value = 1) => Enumerable.Repeat(value, 192).ToArray();

    private sealed class View : IProgress<WakeTrainingProgress>
    {
        public WakeTrainingProgress? Last { get; private set; }
        public void Report(WakeTrainingProgress value) => Last = value;
        public float[][] Draw(bool reduced = false) => WakeTrainingProgress.DisplayTraces(Last, reduced);
    }

    [Fact]
    public void LiveTraceRollsAndStopsWithoutAStaleCallbackRepopulatingIt()
    {
        using var meter = new WakeTrainingMeter();
        var listening = WakeTrainingProgress.Listening(1, meter);
        var rows = WakeTrainingProgress.DisplayTraces(listening, false);
        Assert.Equal(5, rows.Length);
        Assert.All(rows, row => Assert.Empty(row));
        for (int i = 0; i < 240; i++) meter.Update(i / 240f);
        var live = WakeTrainingProgress.DisplayTraces(listening, false);
        Assert.NotSame(rows, live);
        Assert.Equal(24, live[1].Length);
        Assert.Equal(216 / 240f, live[1][0]);
        Assert.Equal(239 / 240f, live[1][^1]);
        Assert.All(WakeTrainingProgress.DisplayTraces(listening, true), row => Assert.Empty(row));
        meter.Stop();
        meter.Update(1);
        Assert.Equal(0, meter.Read(false));
        Assert.All(live[1], x => Assert.Equal(0, x));
        Assert.All(WakeTrainingProgress.DisplayTraces(listening, false), row => Assert.Empty(row));
        Assert.Equal(239 / 240f, meter.Trace(false)[^1]);
    }

    [Fact]
    public void PeakEnvelopeKeepsShortPeaksClampsAndDropsSilence()
    {
        using var meter = new WakeTrainingMeter();
        meter.Update(float.NaN);
        meter.Update(-.3f);
        for (int i = 0; i < 48; i++) meter.Update(i == 17 ? 2 : .2f);
        meter.Update(0);
        meter.Stop();
        var trace = meter.Trace(false);
        Assert.Equal(24, trace.Length);
        Assert.Equal(1, trace[8]);
        Assert.Equal(23, trace.Count(x => x == .2f));
        meter.Dispose();
        Assert.Empty(meter.Trace(false));
    }

    [Fact]
    public void RetryKeepsAcceptedRowsButNeverShowsTheRejectedCapture()
    {
        using var training = new WakeTrainingSession();
        using var accepted = new WakeTrainingMeter();
        accepted.Update(.63f);
        accepted.Stop();
        training.Add(Features(), 1, accepted);
        using var failed = new WakeTrainingMeter();
        failed.Update(.99f);
        var view = new View();
        training.Report(view, WakeTrainingProgress.Listening(1, failed));
        Assert.Equal(.99f, view.Draw()[1][^1]);
        Assert.Empty(view.Draw(reduced: true)[1]);
        Assert.Equal(.63f, view.Draw(reduced: true)[0][0]);
        failed.Stop();
        training.Report(view, WakeTrainingProgress.Retry(1, "Try again"));
        Assert.Equal(.63f, view.Draw()[0][0]);
        Assert.All(view.Draw().Skip(1), row => Assert.Empty(row));
    }

    [Fact]
    public void RetainedTracesFollowTheSelectedExamplesWhenFirstSampleIsAnOutlier()
    {
        using var training = new WakeTrainingSession();
        var view = new View();
        for (int i = 0; i <= 5; i++)
        {
            using var meter = new WakeTrainingMeter();
            meter.Update(i == 0 ? .99f : i / 10f);
            meter.Stop();
            var count = training.AcceptedCount;
            var update = training.Add(Features(i == 0 ? -1 : 1), 1, meter);
            training.Report(view, WakeTrainingProgress.AfterExample(count, update));
        }
        Assert.True(training.TryCreateProfile(out var profile));
        Assert.True(profile!.IsValid);
        var visible = view.Draw();
        Assert.Equal(new float[] { .1f, .2f, .3f, .4f, .5f }, visible.Select(x => x[0]));
        Assert.DoesNotContain("Trace", System.Text.Json.JsonSerializer.Serialize(profile));
        training.Dispose();
        Assert.All(visible, row => Assert.All(row, x => Assert.Equal(0, x)));
        Assert.All(WakeTrainingProgress.DisplayTraces(null, false), row => Assert.Empty(row));
    }

    [Fact]
    public void CanceledOrFailedTrainingClearsReferencesAlreadyQueuedForTheView()
    {
        var view = new View();
        using (var training = new WakeTrainingSession())
        using (var meter = new WakeTrainingMeter())
        {
            meter.Update(.7f);
            training.Add(Features(), 1, meter);
            training.Report(view, WakeTrainingProgress.Checking(1));
            Assert.Equal(.7f, view.Draw()[0][0]);
        }
        Assert.All(view.Draw(), row => Assert.All(row, x => Assert.Equal(0, x)));
    }
}
