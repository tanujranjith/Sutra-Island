using System.Runtime.InteropServices;
using DynamicIsland.Windows.Interop;

namespace DynamicIsland.Windows.Services;

internal sealed record SessionMixer(string Id, string Name, int Level, bool Muted)
{
    // Reacquire the session by its instance id on commit. Never use stale indices after an app closes.
    internal static List<SessionMixer> Read(string? target = null, int? level = null, bool? mute = null)
    {
        List<SessionMixer> rows = [];
        var (device, manager) = CoreAudioFactory.ActivateDefault<IAudioSessionManager2>();
        IAudioSessionEnumerator? sessions = null;
        try
        {
            Marshal.ThrowExceptionForHR(manager.GetSessionEnumerator(out sessions));
            Marshal.ThrowExceptionForHR(sessions.GetCount(out var count));
            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl? item = null;
                try
                {
                    if (sessions.GetSession(i, out item) < 0 || item is not IAudioSessionControl2 info || item is not ISimpleAudioVolume volume ||
                        item.GetState(out var state) < 0 || (int)state == 2 ||
                        info.GetSessionInstanceIdentifier(out var id) < 0 || string.IsNullOrEmpty(id) || (target != null && target != id)) continue;
                    if (level.HasValue) Marshal.ThrowExceptionForHR(volume.SetMasterVolume(Math.Clamp(level.Value,0,100)/100f, 0));
                    if (mute.HasValue) Marshal.ThrowExceptionForHR(volume.SetMute(mute.Value,0));
                    Marshal.ThrowExceptionForHR(volume.GetMasterVolume(out var actual));
                    Marshal.ThrowExceptionForHR(volume.GetMute(out var muted));
                    if (info.GetProcessId(out var pid) < 0) continue;
                    string name = "System sounds";
                    if (pid != 0)
                    {
                        using var app = System.Diagnostics.Process.GetProcessById((int)pid);
                        name = app.ProcessName;
                    }
                    rows.Add(new(id,name,(int)Math.Round(actual*100),muted));
                }
                catch (Exception) when (target == null) { /* Session ended during enumeration. */ }
                finally { CoreAudioFactory.Release(item); }
            }
            return rows;
        }
        finally { CoreAudioFactory.Release(sessions); CoreAudioFactory.Release(manager); CoreAudioFactory.Release(device); }
    }
}
