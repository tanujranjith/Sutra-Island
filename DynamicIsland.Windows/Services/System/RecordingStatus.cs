using System.Diagnostics;

namespace DynamicIsland.Windows.Services;

// Opt-in observation of OBS's own start and stop events. Never infer recording
// from a running app, microphone use, or the existence of an output file.
internal static class RecordingStatus
{
    internal static bool IsRecording(IEnumerable<string> lines)
    {
        bool active=false;
        foreach(var line in lines)
        {
            if (line.EndsWith("==== Recording Start ===============================================",StringComparison.Ordinal)
                || line.Contains("==== Recording Start ====",StringComparison.Ordinal)) active=true;
            if (line.Contains("==== Recording Stop ====",StringComparison.Ordinal) ||
                line.Contains("==== Shutting down",StringComparison.Ordinal)) active=false;
        }
        return active;
    }

    internal static bool ReadObs()
    {
        try
        {
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"obs-studio","logs");
            if (!Directory.Exists(folder)) return false;
            var processes=Process.GetProcessesByName("obs64");
            try
            {
                if (processes.Length!=1) return false;
                var started=processes[0].StartTime.ToUniversalTime();
                var log=new DirectoryInfo(folder).EnumerateFiles("*.txt")
                    .Where(f=>f.CreationTimeUtc>=started.AddSeconds(-1) && f.CreationTimeUtc<=started.AddMinutes(2))
                    .MaxBy(f=>f.CreationTimeUtc);
                if (log==null || log.Length>8*1024*1024 || log.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
                using var stream=log.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete);
                using var reader=new StreamReader(stream);
                IEnumerable<string> Events()
                {
                    while(reader.ReadLine() is {} line) yield return line.TrimEnd();
                }
                return IsRecording(Events()) && !processes[0].HasExited;
            }
            finally { foreach(var process in processes) process.Dispose(); }
        }
        catch(Exception) { return false; }
    }
}
