using System.Runtime.InteropServices;
using DynamicIsland.Windows.Interop;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Services;

public sealed class AudioSessionService(LoggingService log) : IDisposable, Infrastructure.CommandPalette.IPaletteAudioControl, Infrastructure.CommandPalette.IPaletteOutputControl, Infrastructure.CommandPalette.IPaletteVerifiedAudioControl
{
    internal volatile uint AudibleProcessId;
    private const float AudibleThreshold = 0.008f;
    private readonly CancellationTokenSource _shutdown = new();
    private Thread? _thread;
    private readonly object _controlGate = new();
    private int _pollIntervalMilliseconds = 400;
    private readonly AutoResetEvent _levelChanged = new(false);
    private readonly object _inputGate = new();
    private int _pendingVolume = -1, _pendingDelta;
    private bool _toggleMute;
    private IAudioEndpointVolume? _observed;
    private string? _observedId;
    private nint _callback;
    private bool _disposed;

    // Windows invokes this on a Core Audio thread. Do not query COM, take locks,
    // release interfaces, or touch WPF from OnNotify.
    [ComVisible(true), Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEndpointChange
    {
        [PreserveSig] int OnNotify(nint data);
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class EndpointChange(AutoResetEvent signal) : IEndpointChange
    {
        public int OnNotify(nint data)
        {
            try { signal.Set(); }
            catch (ObjectDisposedException) { }
            return 0;
        }
    }

    // Slider drags are replaceable. Keep only the newest target and leave the
    // synchronous, verified command API intact for Assistant transactions.
    internal void QueueMasterVolume(int percent) => QueueInput(Math.Clamp(percent,0,100),0,false);
    internal void QueueVolumeStep(int delta) => QueueInput(-1,delta,false);
    internal void QueueMuteToggle() => QueueInput(-1,0,true);

    private void QueueInput(int absolute,int step,bool mute)
    {
        lock (_inputGate)
        {
            if (_disposed) return;
            if (absolute>=0) { _pendingVolume=absolute; _pendingDelta=0; }
            if (_pendingVolume>=0) _pendingVolume=Math.Clamp(_pendingVolume+step,0,100);
            else _pendingDelta=Math.Clamp(_pendingDelta+step,-100,100);
            _toggleMute ^= mute;
            _levelChanged.Set();
        }
    }

    private void StopObserving()
    {
        var endpoint = _observed;
        _observed = null;
        _observedId = null;
        if (_callback != 0)
        {
            try { endpoint?.UnregisterControlChangeNotify(_callback); }
            catch (COMException) { }
            finally { Marshal.Release(_callback); _callback = 0; }
        }
        CoreAudioFactory.Release(endpoint);
    }

    private void Observe(AudioState state)
    {
        if (_observed != null && state.Availability == AudioAvailability.Available &&
            state.OutputDeviceId == _observedId) return;
        StopObserving();
        if (state.Availability != AudioAvailability.Available) return;
        IMMDevice? device = null;
        try
        {
            (device, _observed) = CoreAudioFactory.ActivateDefault<IAudioEndpointVolume>();
            _observedId = CoreAudioFactory.IdOf(device);
            _callback = Marshal.GetComInterfaceForObject(new EndpointChange(_levelChanged), typeof(IEndpointChange));
            Marshal.ThrowExceptionForHR(_observed.RegisterControlChangeNotify(_callback));
            // Close the registration race with the level read in ReadState.
            _levelChanged.Set();
        }
        catch (Exception ex)
        {
            StopObserving();
            log.Debug($"Endpoint notifications unavailable. Using polling. {ex.Message}");
        }
        finally { CoreAudioFactory.Release(device); }
    }

    private void ReadLevel()
    {
        int requested,delta;
        bool toggle;
        lock (_inputGate)
        {
            requested=_pendingVolume;
            delta=_pendingDelta;
            toggle=_toggleMute;
            _pendingVolume=-1;
            _pendingDelta=0;
            _toggleMute=false;
        }
        if (requested>=0) ChangeVolume(requested,relative:false);
        else if (delta!=0) ChangeVolume(delta,relative:true);
        if (toggle) ChangeMute(null);
        if (_observed == null || _observedId != Current.OutputDeviceId) return;
        try
        {
            Marshal.ThrowExceptionForHR(_observed.GetMasterVolumeLevelScalar(out var scalar));
            Marshal.ThrowExceptionForHR(_observed.GetMute(out var muted));
            var level = (int)Math.Round(Math.Clamp(scalar, 0, 1)*100);
            if (Current.MasterVolumePercent == level && Current.SystemMuted == muted) return;
            Current = Current with { MasterVolumePercent = level, SystemMuted = muted };
            Changed?.Invoke(this, Current);
        }
        catch (COMException) { StopObserving(); }
    }

    public event EventHandler<AudioState>? Changed;
    public AudioState Current { get; private set; } = AudioState.Unknown;

    public void ConfigurePolling(int intervalMilliseconds) =>
        Interlocked.Exchange(ref _pollIntervalMilliseconds, Math.Clamp(intervalMilliseconds, 100, 3000));

    public void Start()
    {
        if (_thread is not null) return;
        _thread = new Thread(PollLoop) { IsBackground = true, Name = "DynamicIsland.CoreAudio" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public void SetMasterVolume(int percent)
        => ChangeVolume(percent, relative: false);

    public Task<AudioState> ApplyVerifiedAudioAsync(int? absolute, int? delta, bool? muted, CancellationToken token) => Task.Run(() =>
    {
        lock (_controlGate)
        {
            token.ThrowIfCancellationRequested();
            IAudioEndpointVolume? endpoint = null; IMMDevice? device = null;
            try
            {
                (device, endpoint) = CoreAudioFactory.ActivateDefault<IAudioEndpointVolume>();
                Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out var before));
                var expected = Math.Clamp(absolute ?? (int)Math.Round(before * 100) + (delta ?? 0), 0, 100);
                if (absolute is not null || delta is not null) Marshal.ThrowExceptionForHR(endpoint.SetMasterVolumeLevelScalar(expected / 100f, nint.Zero));
                if (muted is bool mute) Marshal.ThrowExceptionForHR(endpoint.SetMute(mute, nint.Zero));
                Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out var after));
                Marshal.ThrowExceptionForHR(endpoint.GetMute(out var actualMute));
                var actual = (int)Math.Round(after * 100);
                if ((absolute is not null || delta is not null) && Math.Abs(actual - expected) > 1 || muted is not null && actualMute != muted)
                    throw new InvalidOperationException("Windows did not confirm the audio change. Try again.");
                Current = Current with { MasterVolumePercent = actual, SystemMuted = actualMute, Availability = AudioAvailability.Available };
                Changed?.Invoke(this, Current); return Current;
            }
            finally { CoreAudioFactory.Release(endpoint); CoreAudioFactory.Release(device); }
        }
    }, token);

    public void AdjustMasterVolume(int delta)
        => ChangeVolume(delta, relative: true);

    private void ChangeVolume(int amount, bool relative)
    {
        lock (_controlGate)
        {
            IAudioEndpointVolume? endpoint = null;
            IMMDevice? device = null;
            try
            {
                (device, endpoint) = CoreAudioFactory.ActivateDefault<IAudioEndpointVolume>();
                Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out var current));
                var percent = Math.Clamp((relative ? (int)Math.Round(current * 100) : 0) + amount, 0, 100);
                Marshal.ThrowExceptionForHR(endpoint.SetMasterVolumeLevelScalar(percent / 100f, nint.Zero));
                Current = Current with { MasterVolumePercent = percent };
                Changed?.Invoke(this, Current);
            }
            catch (Exception ex) { log.Error("Unable to set master volume", ex); }
            finally { CoreAudioFactory.Release(endpoint); CoreAudioFactory.Release(device); }
        }
    }

    public void SetMuted(bool muted)
        => ChangeMute(muted);

    public void ToggleMuted() => ChangeMute(null);

    private void ChangeMute(bool? requested)
    {
        lock (_controlGate)
        {
            IAudioEndpointVolume? endpoint = null;
            IMMDevice? device = null;
            try
            {
                (device, endpoint) = CoreAudioFactory.ActivateDefault<IAudioEndpointVolume>();
                Marshal.ThrowExceptionForHR(endpoint.GetMute(out var current));
                var muted = requested ?? !current;
                Marshal.ThrowExceptionForHR(endpoint.SetMute(muted, nint.Zero));
                Current = Current with { SystemMuted = muted };
                Changed?.Invoke(this, Current);
            }
            catch (Exception ex) { log.Error("Unable to update master mute", ex); }
            finally { CoreAudioFactory.Release(endpoint); CoreAudioFactory.Release(device); }
        }
    }

    /// <summary>Active output endpoints as (id, name) pairs, for the in-island device picker.</summary>
    public IReadOnlyList<(string Id, string Name)> GetOutputDevices()
    {
        try { return CoreAudioFactory.GetRenderEndpoints(); }
        catch (Exception ex) { log.Debug($"Enumerating output devices failed: {ex.Message}"); return []; }
    }

    /// <summary>Switches the system default output device to the given endpoint id.</summary>
    public void SetDefaultOutputDevice(string deviceId)
    {
        try { CoreAudioFactory.SetDefaultRenderDevice(deviceId); }
        catch (Exception ex) { log.Error("Unable to switch output device", ex); }
    }

    public Task<IReadOnlyList<AudioOutputDevice>> GetPaletteOutputsAsync() => Task.Run<IReadOnlyList<AudioOutputDevice>>(() =>
    {
        lock (_controlGate)
        {
            var devices = CoreAudioFactory.GetRenderEndpoints();
            var currentId = ReadState().OutputDeviceId;
            return devices.Select(device => new AudioOutputDevice(device.Id, device.Name, device.Id == currentId)).ToArray();
        }
    });

    public Task SwitchPaletteOutputAsync(string id) => Task.Run(() =>
    {
        lock (_controlGate)
        {
            if (!CoreAudioFactory.GetRenderEndpoints().Any(device => device.Id == id))
                throw new InvalidOperationException("That output device disconnected. Refresh the list.");
            CoreAudioFactory.SetDefaultRenderDevice(id);
            var next = ReadState();
            if (next.OutputDeviceId != id) throw new InvalidOperationException("Windows did not switch output devices. Try again.");
            Current = next; Changed?.Invoke(this, next);
        }
    });

    private void PollLoop()
    {
        var token = _shutdown.Token;
        WaitHandle[] handles = [token.WaitHandle, _levelChanged];
        long nextPoll = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (Environment.TickCount64 >= nextPoll)
                {
                    lock (_controlGate)
                    {
                        var next = ReadState();
                        Observe(next);
                        if (next != Current)
                        {
                            Current = next;
                            Changed?.Invoke(this, next);
                        }
                        var interval = Volatile.Read(ref _pollIntervalMilliseconds);
                        var delay = next.ActiveAudioOutput ? interval : Math.Max(1000, (interval * 5 + 1) / 2);
                        // Keep a short fallback when notification registration failed.
                        if (_observed == null && next.Availability == AudioAvailability.Available)
                            delay = Math.Min(125, delay);
                        nextPoll = Environment.TickCount64 + delay;
                    }
                }
                var wake = WaitHandle.WaitAny(handles, (int)Math.Max(0,nextPoll - Environment.TickCount64));
                if (wake == 0) break;
                if (wake != 1) continue;
                lock (_controlGate) ReadLevel();
                if (_observed == null) nextPoll = 0;
            }
        }
        finally
        {
            StopObserving();
            _levelChanged.Dispose();
            _shutdown.Dispose();
        }
    }

    private AudioState ReadState()
    {
        IMMDevice? endpointDevice = null;
        IAudioEndpointVolume? endpointVolume = null;
        IAudioMeterInformation? endpointMeter = null;
        IAudioSessionManager2? manager = null;
        IAudioSessionEnumerator? sessions = null;
        try
        {
            (endpointDevice, endpointVolume) = CoreAudioFactory.ActivateDefault<IAudioEndpointVolume>();
            endpointVolume.GetMasterVolumeLevelScalar(out var volume);
            endpointVolume.GetMute(out var systemMuted);

            (_, endpointMeter) = CoreAudioFactory.ActivateDefault<IAudioMeterInformation>();
            endpointMeter.GetPeakValue(out var endpointPeak);

            (_, manager) = CoreAudioFactory.ActivateDefault<IAudioSessionManager2>();
            Marshal.ThrowExceptionForHR(manager.GetSessionEnumerator(out sessions));
            sessions.GetCount(out var count);
            var active = 0;
            var audible = 0;
            uint audiblePid = 0;
            var anyMuted = false;

            for (var index = 0; index < count; index++)
            {
                IAudioSessionControl? control = null;
                try
                {
                    if (sessions.GetSession(index, out control) < 0) continue;
                    if (control.GetState(out var state) < 0 || state != AudioSessionState.Active) continue;
                    active++;
                    var muted = control is ISimpleAudioVolume simple && simple.GetMute(out var sessionMuted) >= 0 && sessionMuted;
                    anyMuted |= muted;
                    if (control is IAudioMeterInformation meter && meter.GetPeakValue(out var peak) >= 0 && peak >= AudibleThreshold)
                    {
                        audible++;
                        if (!muted && control is IAudioSessionControl2 source) source.GetProcessId(out audiblePid);
                    }
                }
                catch { }
                finally { CoreAudioFactory.Release(control); }
            }

            AudibleProcessId = !systemMuted && audible == 1 ? audiblePid : 0;
            return new AudioState
            {
                Availability = AudioAvailability.Available,
                MasterVolumePercent = (int)Math.Round(Math.Clamp(volume, 0f, 1f) * 100),
                SystemMuted = systemMuted,
                AnySessionMuted = anyMuted,
                ActiveAudioOutput = !systemMuted && (endpointPeak >= AudibleThreshold || audible > 0),
                ActiveSessionCount = active,
                AudibleSessionCount = audible,
                OutputDeviceId = CoreAudioFactory.IdOf(endpointDevice),
                OutputDeviceName = CoreAudioFactory.FriendlyNameOf(endpointDevice)
            };
        }
        catch (COMException ex)
        {
            AudibleProcessId = 0;
            log.Debug($"CoreAudio unavailable: 0x{ex.HResult:X8}");
            return new AudioState { Availability = AudioAvailability.Unsupported };
        }
        catch (Exception ex)
        {
            AudibleProcessId = 0;
            log.Error("CoreAudio polling failed", ex);
            return AudioState.Unknown;
        }
        finally
        {
            CoreAudioFactory.Release(sessions);
            CoreAudioFactory.Release(manager);
            CoreAudioFactory.Release(endpointMeter);
            CoreAudioFactory.Release(endpointVolume);
            CoreAudioFactory.Release(endpointDevice);
        }
    }

    public void Dispose()
    {
        lock (_inputGate)
        {
            if (_disposed) return;
            _disposed=true;
        }
        if (_thread == null) { _levelChanged.Dispose(); _shutdown.Dispose(); return; }
        _shutdown.Cancel();
        _thread.Join(TimeSpan.FromSeconds(1));
    }
}
