namespace DynamicIsland.Windows.Models;

internal enum ConnectionPhase { Online, Offline, Restored }

internal sealed class OfflineRecovery
{
    private long _deadline;
    internal ConnectionPhase Phase { get; private set; }
    internal int SecondsLeft(long now) => (int)Math.Max(0, (_deadline - now + 999) / 1000);

    internal void Observe(bool online, long now)
    {
        if (!online)
        {
            Phase = ConnectionPhase.Offline;
            _deadline = now + 10000;
        }
        else if (Phase == ConnectionPhase.Offline)
        {
            Phase = ConnectionPhase.Restored;
            _deadline = now + 2500;
        }
        else if (Phase == ConnectionPhase.Restored && now >= _deadline)
            Phase = ConnectionPhase.Online;
    }
}
