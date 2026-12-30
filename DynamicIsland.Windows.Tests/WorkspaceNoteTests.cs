using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using Xunit;

namespace DynamicIsland.Windows.Tests;

public sealed class WorkspaceNoteTests
{
    [Fact]
    public async Task FailedDraftSurvivesRetryAndAddsOnlyOneNote()
    {
        var draft = new WorkspaceNoteDraft { Text = "  Send the slides  " };
        var saved = new List<CapturedNote>();
        await Assert.ThrowsAsync<IOException>(() => draft.SaveAsync(_ => throw new IOException("Disk full")));
        Assert.Equal("  Send the slides  ", draft.Text);
        Assert.False(draft.IsSaving);
        Assert.True(await draft.SaveAsync(text =>
        {
            saved.Add(WorkspaceNoteDraft.Capture(text));
            return Task.CompletedTask;
        }));
        Assert.Equal("Send the slides", Assert.Single(saved).Text);
        Assert.Empty(draft.Text);
    }

    [Theory]
    [InlineData("Updated draft")]
    [InlineData("Original")]
    public async Task RepeatedSaveIsIgnoredAndEditsDuringWriteAreNeverCleared(string finalText)
    {
        var draft = new WorkspaceNoteDraft { Text = "Original" };
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var save = draft.SaveAsync(text => { Assert.Equal("Original", text); return done.Task; });
        Assert.True(draft.IsSaving);
        Assert.False(await draft.SaveAsync(_ => throw new InvalidOperationException("duplicate")));
        draft.Text = "Editing from the other window";
        draft.Text = finalText;
        done.SetResult();
        Assert.True(await save);
        Assert.Equal(finalText, draft.Text);
        Assert.False(draft.IsSaving);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LaterPreferencesUseTheCommittedNotesAndFlushEvenAfterIoFailure(bool succeed)
    {
        var writes = new OrderedBackgroundWork();
        var original = new List<CapturedNote> { WorkspaceNoteDraft.Capture("Existing") };
        var proposed = new List<CapturedNote> { WorkspaceNoteDraft.Capture("New"), original[0] };
        var pending = new WorkspaceNoteCommit(original, proposed);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        byte[]? stored = null;
        var first = writes.Enqueue(() => pending.WriteAsync(async () =>
        {
            await release.Task;
            if (!succeed) throw new UnauthorizedAccessException("Read only");
        }));
        var later = writes.Enqueue(() =>
        {
            stored = pending.ChooseSnapshot([1], [2]);
            return Task.CompletedTask;
        });
        Assert.False(later.IsCompleted);
        Assert.Single(original);
        release.SetResult();
        await writes.FlushAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await Task.WhenAll(first, later);
        Assert.Equal(succeed ? (byte)2 : (byte)1, Assert.Single(stored!));
        if (succeed) Assert.Same(proposed, pending.Confirm(original));
        else
        {
            var error = Assert.Throws<IOException>(() => pending.Confirm(original));
            Assert.IsType<UnauthorizedAccessException>(error.InnerException);
        }
        Assert.Single(original);
    }

    [Fact]
    public async Task ResetDuringNoteRemovalDoesNotRestoreOldPreferences()
    {
        var before = new List<CapturedNote> { WorkspaceNoteDraft.Capture("Existing") };
        var removal = new WorkspaceNoteCommit(before, []);
        await removal.WriteAsync(() => Task.CompletedTask);
        var reset = new List<CapturedNote>();
        Assert.False(removal.AppliesTo(reset));
        Assert.Throws<InvalidOperationException>(() => removal.Confirm(reset));
        Assert.Empty(reset);
    }

    [Fact]
    public async Task FailedWriteLeavesThePreviousFileUntouchedAndAllowsRetry()
    {
        var folder = Directory.CreateTempSubdirectory("sutra-notes-");
        try
        {
            var path = Path.Combine(folder.FullName, "settings.json");
            await File.WriteAllTextAsync(path, "old");
            Directory.CreateDirectory(path + ".tmp");
            var failed = new WorkspaceNoteCommit([], []);
            await failed.WriteAsync(() => WorkspaceNoteCommit.ReplaceFileAsync(path, "new"u8.ToArray()));
            Assert.Throws<IOException>(() => failed.Confirm([]));
            Assert.Equal("old", await File.ReadAllTextAsync(path));
            Directory.Delete(path + ".tmp");
            await WorkspaceNoteCommit.ReplaceFileAsync(path, "new"u8.ToArray());
            Assert.Equal("new", await File.ReadAllTextAsync(path));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task FailedRenameRemovesTheTemporaryCopy()
    {
        var folder = Directory.CreateTempSubdirectory("sutra-notes-");
        try
        {
            var path = Path.Combine(folder.FullName, "settings.json");
            Directory.CreateDirectory(path);
            var commit = new WorkspaceNoteCommit([], []);
            await commit.WriteAsync(() => WorkspaceNoteCommit.ReplaceFileAsync(path, "note"u8.ToArray()));
            Assert.Throws<IOException>(() => commit.Confirm([]));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void EmptyAndOversizedNotesAreRejectedBeforePersistence()
    {
        Assert.Throws<ArgumentException>(() => WorkspaceNoteDraft.Capture("  \r\n "));
        Assert.Throws<ArgumentException>(() => WorkspaceNoteDraft.Capture(new string('a', 4001)));
        Assert.Equal(4000, WorkspaceNoteDraft.Capture(new string('a', 4000)).Text.Length);
    }
}
