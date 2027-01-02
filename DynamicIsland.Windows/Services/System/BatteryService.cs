using System.Runtime.InteropServices;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Services;

public sealed class BatteryService : IDisposable
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        // Charging and plug/unplug state should appear promptly in the island.
        Interval = TimeSpan.FromSeconds(2)
    };

    private bool _warned;

    public event EventHandler<BatteryState>? Changed;
    public event EventHandler<int>? LowBattery; // fires once per low episode with the percentage
    public BatteryState Current { get; private set; } = BatteryState.Unavailable;
    public int LowThreshold { get; set; } = 15;
    public bool WarningsEnabled { get; set; } = true;

    public void ConfigurePolling(TimeSpan interval)
    {
        var normalized = TimeSpan.FromSeconds(Math.Clamp(interval.TotalSeconds, 1, 60));
        if (_timer.Interval != normalized) _timer.Interval = normalized;
    }

    public BatteryService() => _timer.Tick += (_, _) => Refresh();

    public void Start()
    {
        Refresh();
        _timer.Start();
    }

    public void Refresh()
    {
        var status = new SystemPowerStatus();
        var success = GetSystemPowerStatus(ref status);
        var next = DecodeStatus(success, status.ACLineStatus, status.BatteryFlag,
            status.BatteryLifePercent, status.BatteryLifeTime);

        // Low-battery alert: fire once when crossing below the threshold on battery; reset on charge/recover.
        if (next.IsAvailable && WarningsEnabled && !next.IsPluggedIn && !next.IsCharging && next.Percentage <= LowThreshold)
        {
            if (!_warned) { _warned = true; LowBattery?.Invoke(this, next.Percentage); }
        }
        else if (next.IsCharging || next.Percentage > LowThreshold + 5) _warned = false;

        if (next == Current) return;
        Current = next;
        Changed?.Invoke(this, next);
    }

    internal static BatteryState DecodeStatus(bool success, byte acLineStatus, byte batteryFlag, byte percentage, int secondsRemaining)
    {
        const byte unknown = 255, noBattery = 128, charging = 8;
        if (!success || percentage == unknown || batteryFlag != unknown && (batteryFlag & noBattery) != 0)
            return BatteryState.Unavailable;
        var pluggedIn = acLineStatus == 1;
        // AC power can be present while a battery is held at a charge limit.
        // Only Windows' charging flag establishes that charging is taking place.
        var isCharging = batteryFlag != unknown && (batteryFlag & charging) != 0;
        var minutes = secondsRemaining >= 0 ? secondsRemaining / 60 : -1;
        return new BatteryState(true, Math.Clamp((int)percentage, 0, 100), isCharging, pluggedIn, minutes);
    }

    public void Dispose() => _timer.Stop();

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(ref SystemPowerStatus status);
}
