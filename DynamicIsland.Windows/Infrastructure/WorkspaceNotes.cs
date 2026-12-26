using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Infrastructure;

/// <summary>One in-memory draft for the Island panel and full workspace window.</summary>
internal sealed class WorkspaceNoteDraft : ObservableObject
{
    private string _text = "";
    private bool _saving;
    private long _revision;
    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _revision++;
            SetProperty(ref _text, value);
        }
    }
    public bool IsSaving { get => _saving; private set => SetProperty(ref _saving, value); }

    public async Task<bool> SaveAsync(Func<string, Task> persist)
    {
        if (IsSaving) return false;
        var revision = _revision;
        var submitted = Text;
        IsSaving = true;
        try
        {
            await persist(submitted);
            // The user may have started another note while the file was being written.
            if (_revision == revision) Text = "";
            return true;
        }
        finally { IsSaving = false; }
    }

    internal static CapturedNote Capture(string text)
    {
        text = text.Trim();
        if (text.Length == 0) throw new ArgumentException("Write a note first.");
        if (text.Length > 4000) throw new ArgumentException("A quick note can contain up to 4,000 characters.");
        return new CapturedNote(text, DateTimeOffset.Now);
    }
}

/// <summary>A staged notes change shared with preference snapshots queued before UI confirmation.</summary>
internal sealed class WorkspaceNoteCommit(List<CapturedNote> original, List<CapturedNote> proposed)
{
    private Exception? _failure;
    private bool _written;
    public List<CapturedNote> Proposed => proposed;
    public bool AppliesTo(List<CapturedNote> current) => ReferenceEquals(original, current);

    // Keep the previous file intact until the entire snapshot is on disk. The caller serializes writers.
    internal static async Task ReplaceFileAsync(string path, byte[] snapshot)
    {
        var temporary = path + ".tmp";
        var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None,
            bufferSize: 4096, useAsync: true);
        try
        {
            await using (stream)
            {
                await stream.WriteAsync(snapshot).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    // The shared settings queue must remain flushable on shutdown, including after a failed note save.
    public async Task WriteAsync(Func<Task> write)
    {
        try { await write().ConfigureAwait(false); _written = true; }
        catch (Exception ex) { _failure = ex; }
    }

    public byte[] ChooseSnapshot(byte[] originalSnapshot, byte[] stagedSnapshot) =>
        _written ? stagedSnapshot : originalSnapshot;

    public List<CapturedNote> Confirm(List<CapturedNote> current)
    {
        if (!_written) throw new IOException("Couldn't save the note. Check disk space and folder permissions, then try again.", _failure);
        if (!AppliesTo(current)) throw new InvalidOperationException("Settings changed during the save. Check your notes and try again.");
        return proposed;
    }
}
