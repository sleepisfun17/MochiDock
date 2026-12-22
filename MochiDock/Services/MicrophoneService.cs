using System.Runtime.InteropServices;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Follows whether the default microphone is muted, whoever changes it (this app, Windows, a headset button). Windows' callbacks only
/// set a flag and queue a read on the thread pool: no COM call and no lock inside a callback, because unregistering waits for them.
/// </summary>
public sealed class MicrophoneService : IDisposable
{
    private readonly object _work = new();   // one read or rebuild at a time, always on a pool thread
    private readonly VolumeCallback _volumeCallback;
    private readonly DeviceCallback _deviceCallback;
    private AudioEndpointService.IMMDeviceEnumerator? _enumerator;
    private List<AudioEndpointService.IAudioEndpointVolume> _watched = new();
    private volatile bool _devicesChanged = true, _disposed;
    private int _queued, _state = -1;

    public MicrophoneService()
    {
        _volumeCallback = new(this);
        _deviceCallback = new(this);
    }

    /// <summary>Null when there is no microphone, or before the first read.</summary>
    public bool? Muted => Volatile.Read(ref _state) switch { 0 => false, 1 => true, _ => null };

    /// <summary>Raised on a pool thread when <see cref="Muted"/> changes.</summary>
    public event Action? Changed;

    public void Start() => Queue();

    /// <summary>Mutes or unmutes, and returns the real state afterwards.</summary>
    public Task<bool?> ToggleAsync() => Task.Run(() =>
    {
        lock (_work)
        {
            if (SystemTogglesService.GetMicMuted() is { } muted) SystemTogglesService.SetMicMuted(!muted);
        }
        Read();
        return Muted;
    });

    private void Queue()
    {
        if (!_disposed && Interlocked.Exchange(ref _queued, 1) == 0) _ = Task.Run(() => { Volatile.Write(ref _queued, 0); Read(); });
    }

    private void Read()
    {
        bool changed;
        lock (_work)
        {
            if (_disposed) return;
            if (_devicesChanged)
            {
                _devicesChanged = false;   // first: a change during the rebuild sets it again
                Watch();
            }
            int state = SystemTogglesService.GetMicMuted() switch { true => 1, false => 0, null => -1 };
            changed = Interlocked.Exchange(ref _state, state) != state;
        }
        if (changed) Changed?.Invoke();
    }

    private void Watch()
    {
        try
        {
            if (_enumerator == null)
            {
                _enumerator = AudioEndpointService.CreateDeviceEnumerator();
                _enumerator.RegisterEndpointNotificationCallback(_deviceCallback);
            }
            Release();
            _watched = SystemTogglesService.OpenMicrophones(_enumerator);
            foreach (var microphone in _watched) microphone.RegisterControlChangeNotify(_volumeCallback);
        }
        catch (Exception ex) { AppLog.Warn("Microphone", ex); }
    }

    private void Release()
    {
        foreach (var microphone in _watched)
        {
            try { microphone.UnregisterControlChangeNotify(_volumeCallback); } catch { }
            try { Marshal.ReleaseComObject(microphone); } catch { }
        }
        _watched = new();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // Not on the caller's thread: unregistering waits for a callback that is running.
        _ = Task.Run(() =>
        {
            lock (_work)
            {
                Release();
                if (_enumerator == null) return;
                try { _enumerator.UnregisterEndpointNotificationCallback(_deviceCallback); } catch { }
                try { Marshal.ReleaseComObject(_enumerator); } catch { }
                _enumerator = null;
            }
        });
    }

    private sealed class VolumeCallback(MicrophoneService owner) : AudioEndpointService.IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr pNotify)
        {
            // Call apps change the microphone's level all the time; only a different mute state matters. It follows the 16-byte event id.
            if (pNotify != IntPtr.Zero && owner.Muted != (Marshal.ReadInt32(pNotify, 16) != 0)) owner.Queue();
            return 0;
        }
    }

    private sealed class DeviceCallback(MicrophoneService owner) : AudioEndpointService.IMMNotificationClient
    {
        private int Refresh() { owner._devicesChanged = true; owner.Queue(); return 0; }
        public int OnDeviceStateChanged(string pwstrDeviceId, uint dwNewState) => Refresh();
        public int OnDeviceAdded(string pwstrDeviceId) => 0;
        public int OnDeviceRemoved(string pwstrDeviceId) => Refresh();
        public int OnDefaultDeviceChanged(EDataFlow flow, ERole role, string pwstrDefaultDeviceId) => flow == EDataFlow.eCapture ? Refresh() : 0;
        public int OnPropertyValueChanged(string pwstrDeviceId, AudioEndpointService.PropertyKey key) => 0;
    }
}
