using DynamicIsland.Windows.Services.Q;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class WakeTrainingProgressTests
{
    [Fact]
    public void ProgressTracksMatchingSamplesAcrossFailedThirdAttempt()
    {
        var session = new WakeTrainingSession();
        var features = Enumerable.Range(0, 192).Select(i => Math.Sin(i * .21)).ToArray();
        for (var accepted = 0; accepted < WakeDetectionPolicy.RequiredSamples; accepted++)
        {
            if (accepted == 2)
            {
                var rejected = WakeTrainingProgress.AfterExample(accepted, session.Add(new double[192], 1));
                Assert.Equal(WakeTrainingStage.Retry, rejected.Stage);
                Assert.Equal(2, rejected.AcceptedCount);
                Assert.Null(rejected.Meter);
            }
            using var meter = new WakeTrainingMeter();
            var prompt = WakeTrainingProgress.Listening(session.AcceptedCount, meter);
            Assert.Equal(WakeTrainingStage.Listening, prompt.Stage);
            Assert.Equal(accepted, prompt.AcceptedCount);
            Assert.Same(meter, prompt.Meter);
            Assert.Contains($"Example {accepted + 1} of 5", prompt.Message);
            var update = WakeTrainingProgress.AfterExample(session.AcceptedCount, session.Add(features, 1));
            Assert.Equal(WakeTrainingStage.Accepted, update.Stage);
            Assert.Equal(accepted + 1, update.AcceptedCount);
            Assert.Null(update.Meter);
        }
        Assert.True(session.TryCreateProfile(out var profile));
        Assert.True(profile!.IsValid);
    }

    [Fact]
    public void CandidateReplacementDoesNotAdvanceProgress()
    {
        var update = WakeTrainingProgress.AfterExample(3, new(3, SampleAccepted: true, IsComplete: false));
        Assert.Equal(WakeTrainingStage.Retry, update.Stage);
        Assert.Equal(3, update.AcceptedCount);
        Assert.Contains("Keeping 3 of 5", update.Message);
    }

    [Fact]
    public void LocalTranscriptionEndsListeningWithoutAdvancingTheCount()
    {
        var check = WakeTrainingProgress.Checking(2);
        Assert.Equal(WakeTrainingStage.Checking, check.Stage);
        Assert.Equal(2, check.AcceptedCount);
        Assert.Null(check.Meter);
    }

    [Theory]
    [InlineData(.62f, .62f)]
    [InlineData(-1f, 0f)]
    [InlineData(1.5f, 1f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(float.PositiveInfinity, 0f)]
    public void MeterBoundsLevelAndHonorsReducedMotion(float input, float expected)
    {
        using var meter = new WakeTrainingMeter();
        meter.Update(input);
        Assert.Equal(expected, meter.Read(reducedMotion: false));
        Assert.Equal(0, meter.Read(reducedMotion: true));
    }

    [Fact]
    public void LateFramesCannotReactivateOldMeterOrInfluenceNextAttempt()
    {
        var previous = new WakeTrainingMeter();
        previous.Update(.7f);
        previous.Dispose();
        using var next = new WakeTrainingMeter();
        next.Update(.25f);
        previous.Update(1);
        Assert.Equal(0, previous.Read(false));
        Assert.Equal(.25f, next.Read(false));
    }

    [Fact]
    public void StatusOnlyObserverReceivesRetryMessageWithoutMeterData()
    {
        var receiver = new MessageReceiver();
        var adapter = new WakeTrainingProgress.Messages(receiver);
        var retry = WakeTrainingProgress.Retry(2, "Try again after the next prompt.");
        adapter.Report(retry);
        Assert.Equal("Try again after the next prompt.", receiver.Last);
        Assert.Equal(WakeTrainingStage.Retry, retry.Stage);
        Assert.Equal(2, retry.AcceptedCount);
        Assert.Null(retry.Meter);
    }

    private sealed class MessageReceiver : IProgress<string>
    {
        public string? Last { get; private set; }
        public void Report(string value) => Last = value;
    }
}
