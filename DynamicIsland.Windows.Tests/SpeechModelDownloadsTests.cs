using DynamicIsland.Windows.Services.Flow;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class SpeechModelDownloadsTests
{
    [Fact]
    public async Task LanguageChangeQueuesTheNextModelAndReportsCompletionOnlyWhenSettled()
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var paths = new List<string>();
        var notifications = new List<string?>();
        SpeechModelDownloads? models = null;
        models = new SpeechModelDownloads(async path =>
        {
            paths.Add(path);
            if (path == "english")
            {
                started.SetResult();
                await first.Task;
            }
        }, () => notifications.Add(models!.ActivePath));

        var work = models.RequestAsync("english");
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(work, models.RequestAsync("english"));
        Assert.Same(work, models.RequestAsync("multilingual"));
        Assert.Same(work, models.RequestAsync("multilingual"));
        Assert.Equal("english", models.ActivePath);
        Assert.True(models.IsQueued("multilingual"));
        Assert.Equal(["english"], paths);
        first.SetResult();
        await work.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["english", "multilingual"], paths);
        Assert.Null(Assert.Single(notifications));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SwitchingBackOrDisablingSkipsTheQueuedModel(bool switchBack)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var paths = new List<string>();
        var models = new SpeechModelDownloads(path => { paths.Add(path); return gate.Task; }, () => { });
        var work = models.RequestAsync("english");
        Assert.Same(work, models.RequestAsync("multilingual"));
        if (switchBack) Assert.Same(work, models.RequestAsync("english"));
        else models.ClearPending();
        Assert.False(models.IsQueued("multilingual"));
        gate.SetResult();
        await work.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["english"], paths);
        Assert.Null(models.ActivePath);
    }

    [Fact]
    public async Task TransferHashesExactlyWhatWasWrittenAcrossMultipleBuffers()
    {
        var data = new byte[150_003];
        new Random(17).NextBytes(data);
        using var source = new MemoryStream(data);
        using var output = new MemoryStream();
        var (length, digest) = await SpeechModelDownloads.CopyAndHashAsync(
            source, output, data.Length, TimeSpan.FromSeconds(5), _ => { }, CancellationToken.None);
        Assert.Equal(data.Length, length);
        Assert.Equal(data, output.ToArray());
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(data), digest);
    }

    [Fact]
    public async Task OversizeResponseCannotWriteBeyondTheLimit()
    {
        using var source = new MemoryStream(new byte[80_000]);
        using var output = new MemoryStream();
        await Assert.ThrowsAsync<IOException>(() => SpeechModelDownloads.CopyAndHashAsync(
            source, output, 70_000, TimeSpan.FromSeconds(5), _ => { }, CancellationToken.None));
        Assert.InRange(output.Length, 0, 70_000);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StalledBodyIsInterruptedByShutdownOrInactivity(bool shutdown)
    {
        using var stop = new CancellationTokenSource();
        using var source = new StalledStream();
        var idle = shutdown ? TimeSpan.FromMinutes(2) : TimeSpan.FromMilliseconds(30);
        var transfer = SpeechModelDownloads.CopyAndHashAsync(source, Stream.Null, 100, idle, _ => { }, stop.Token);
        if (shutdown) stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }

    [Fact]
    public async Task AFailedAttemptCanBeRetried()
    {
        var attempts = 0;
        var models = new SpeechModelDownloads(_ => ++attempts == 1
            ? Task.FromException(new IOException("Simulated failure")) : Task.CompletedTask, () => { });
        await Assert.ThrowsAsync<IOException>(() => models.RequestAsync("english"));
        Assert.Null(models.ActivePath);
        await models.RequestAsync("english");
        Assert.Equal(2, attempts);
        Assert.Null(models.ActivePath);
    }
}
