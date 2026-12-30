using System.Runtime.InteropServices;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Event-driven WASAPI background guard that enforces user-pinned per-application volume/mute locks across
/// app launches, Store/MSIX updates (such as WhatsApp resetting to 100%), and playback device switches.
/// Registers zero COM listeners while no apps are pinned, and never performs COM work inside Windows audio callbacks or locks.
/// </summary>
public sealed class AppVolumeGuardService : IDisposable
{
    private readonly AudioEndpointService _audioEndpoints;
    private readonly object _gate = new();
    private readonly object _comSerial = new();
    private readonly AppVolumeLoopGuard _loopGuard = new();
    private readonly HashSet<string> _editingKeys = new(StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, AppVolumeLock> _locks = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ManagerRegistration> _managers = [];
    private readonly List<TrackedSession> _tracked = [];
    private int _rebuildQueued;
    private volatile bool _disposed;

    /// <summary>Raised on a worker thread when an audio session is created or changed so open mixers can refresh.</summary>
    public event Action? SessionsChanged;

    public AppVolumeGuardService(AudioEndpointService audioEndpoints)
    {
        _audioEndpoints = audioEndpoints;
        _audioEndpoints.DefaultPlaybackDeviceChanged += OnDefaultDeviceChanged;
    }

    /// <summary>Marks an app as actively being dragged in MochiDock's mixer so the guard never fights the user's slider.</summary>
    public void BeginEditing(string appKey)
    {
        if (string.IsNullOrWhiteSpace(appKey)) return;
        lock (_gate) _editingKeys.Add(appKey);
    }

    /// <summary>Clears the active-drag marker for <paramref name="appKey"/>.</summary>
    public void EndEditing(string appKey)
    {
        if (string.IsNullOrWhiteSpace(appKey)) return;
        lock (_gate) _editingKeys.Remove(appKey);
    }

    private bool IsEditing(string appKey)
    {
        lock (_gate) return _editingKeys.Contains(appKey);
    }

    /// <summary>Replaces the active pinned locks and starts, refreshes, or stops the background WASAPI listeners accordingly.</summary>
    public void Configure(IReadOnlyList<AppVolumeLock>? locks)
    {
        if (_disposed) return;
        var normalized = AppVolumePolicy.NormalizeLocks(locks);
        var map = new Dictionary<string, AppVolumeLock>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in normalized) map[l.AppKey] = l;

        bool changed;
        lock (_gate)
        {
            changed = map.Count != _locks.Count;
            if (!changed)
            {
                foreach (var (k, v) in map)
                {
                    if (!_locks.TryGetValue(k, out var prev) || prev.VolumePercent != v.VolumePercent || prev.IsMuted != v.IsMuted)
                    {
                        changed = true;
                        break;
                    }
                }
            }
            _locks = map;
            _loopGuard.Clear();
        }

        if (changed) QueueRebuild();
    }

    private Dictionary<string, AppVolumeLock> SnapshotLocks()
    {
        lock (_gate) return new Dictionary<string, AppVolumeLock>(_locks, StringComparer.OrdinalIgnoreCase);
    }

    private bool TryGetLock(string appKey, out AppVolumeLock target)
    {
        lock (_gate) return _locks.TryGetValue(appKey, out target!);
    }

    private void OnDefaultDeviceChanged(float _, bool __)
    {
        if (_disposed) return;
        bool hasLocks;
        lock (_gate) hasLocks = _locks.Count > 0;
        if (hasLocks) QueueRebuild();
    }

    private void QueueRebuild()
    {
        if (_disposed) return;
        if (Interlocked.Exchange(ref _rebuildQueued, 1) == 0)
            ThreadPool.QueueUserWorkItem(_ => RunRebuild());
    }

    private void RunRebuild()
    {
        Volatile.Write(ref _rebuildQueued, 0);
        if (_disposed) return;

        lock (_comSerial)
        {
            if (_disposed) return;
            TeardownComLocked();

            var locks = SnapshotLocks();
            if (locks.Count == 0) return;

            AttachToDefaultEndpointsLocked(locks);
        }
    }

    private void AttachToDefaultEndpointsLocked(Dictionary<string, AppVolumeLock> locks)
    {
        var seenDeviceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AudioEndpointService.IMMDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = AudioEndpointService.CreateDeviceEnumerator();
            foreach (var role in AudioSessionService.Roles)
            {
                AudioEndpointService.IMMDevice? device = null;
                try
                {
                    if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, role, out device) != 0 || device == null)
                        continue;

                    if (device.GetId(out string? devId) == 0 && !string.IsNullOrWhiteSpace(devId) && !seenDeviceIds.Add(devId))
                        continue;

                    Guid iid = AudioSessionService.IID_IAudioSessionManager2;
                    if (device.Activate(ref iid, AudioSessionService.CLSCTX_ALL, IntPtr.Zero, out object mgrObj) != 0
                        || mgrObj is not AudioSessionService.IAudioSessionManager2 mgr)
                        continue;

                    var notif = new SessionCreationCallback(this);
                    int hrReg = mgr.RegisterSessionNotification(notif);
                    if (hrReg < 0)
                    {
                        AppLog.Warn("AudioGuard", $"RegisterSessionNotification failed ({role}): 0x{hrReg:X8}");
                        Marshal.ReleaseComObject(mgr);
                        continue;
                    }

                    _managers.Add(new ManagerRegistration(mgr, notif));

                    // Windows requires GetSessionEnumerator to be called once on IAudioSessionManager2 so session notifications fire.
                    AudioSessionService.IAudioSessionEnumerator? sessionEnum = null;
                    try
                    {
                        if (mgr.GetSessionEnumerator(out sessionEnum) == 0 && sessionEnum != null && sessionEnum.GetCount(out int count) == 0)
                        {
                            for (int i = 0; i < count; i++)
                            {
                                if (sessionEnum.GetSession(i, out var ctrl) == 0 && ctrl != null)
                                    AttachOrReleaseSessionLocked(ctrl, locks);
                            }
                        }
                    }
                    finally
                    {
                        if (sessionEnum != null) try { Marshal.ReleaseComObject(sessionEnum); } catch { }
                    }
                }
                catch (Exception ex) { AppLog.Warn("AudioGuard", ex); }
                finally
                {
                    if (device != null) try { Marshal.ReleaseComObject(device); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("AudioGuard", ex);
        }
        finally
        {
            if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch { }
        }
    }

    // Takes ownership of ctrl: either tracks it (and releases later) or releases it immediately.
    private void AttachOrReleaseSessionLocked(AudioSessionService.IAudioSessionControl ctrl, Dictionary<string, AppVolumeLock> locks)
    {
        bool kept = false;
        try
        {
            if (ctrl.GetState(out int state) == 0 && state == AudioSessionService.AudioSessionStateExpired)
                return;

            if (ctrl is not AudioSessionService.IAudioSessionControl2 ctrl2 || ctrl is not AudioSessionService.ISimpleAudioVolume simpleVol)
                return;

            var meta = AudioSessionService.ReadMetadata(ctrl, ctrl2);
            if (!locks.TryGetValue(meta.GroupKey, out var target))
                return;

            EnforceSingleSession(simpleVol, meta.GroupKey, target);

            var events = new SessionEventsCallback(this, ctrl, simpleVol, meta.GroupKey);
            if (ctrl.RegisterAudioSessionNotification(events) == 0)
            {
                _tracked.Add(new TrackedSession(ctrl, events, meta.GroupKey));
                kept = true;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("AudioGuard", ex);
        }
        finally
        {
            if (!kept) try { Marshal.ReleaseComObject(ctrl); } catch { }
        }
    }

    private void EnforceSingleSession(AudioSessionService.ISimpleAudioVolume simpleVol, string appKey, AppVolumeLock target)
    {
        try
        {
            if (simpleVol.GetMasterVolume(out float vol) != 0) vol = 1f;
            if (simpleVol.GetMute(out bool muted) != 0) muted = false;
            int currentPct = AudioMixer.ScalarToPercent(vol);
            if (!AppVolumePolicy.NeedsEnforcement(currentPct, muted, target)) return;

            AppVolumeGuardDecision decision;
            lock (_gate) decision = _loopGuard.TryAcquire(appKey, DateTime.UtcNow);
            if (decision == AppVolumeGuardDecision.JustSuppressed)
            {
                AppLog.Warn("AudioGuard", $"Paused volume lock for '{target.DisplayName}' for {AppVolumePolicy.SuppressionCooldown.TotalSeconds:0}s after repeated external overrides.");
                return;
            }
            if (decision == AppVolumeGuardDecision.Suppressed) return;

            var ctx = AudioSessionService.MochiDockEventContext;
            if (currentPct != target.VolumePercent)
                simpleVol.SetMasterVolume(AudioMixer.PercentToScalar(target.VolumePercent), ref ctx);
            if (muted != target.IsMuted)
                simpleVol.SetMute(target.IsMuted, ref ctx);
        }
        catch (Exception ex)
        {
            AppLog.Warn("AudioGuard", ex);
        }
    }

    private void OnSessionCreatedAsync(AudioSessionService.IAudioSessionControl newSession)
    {
        if (_disposed)
        {
            try { Marshal.ReleaseComObject(newSession); } catch { }
            return;
        }
        ThreadPool.QueueUserWorkItem(_ =>
        {
            if (_disposed)
            {
                try { Marshal.ReleaseComObject(newSession); } catch { }
                return;
            }
            lock (_comSerial)
            {
                if (_disposed)
                {
                    try { Marshal.ReleaseComObject(newSession); } catch { }
                    return;
                }
                var locks = SnapshotLocks();
                if (locks.Count == 0)
                {
                    try { Marshal.ReleaseComObject(newSession); } catch { }
                    return;
                }
                AttachOrReleaseSessionLocked(newSession, locks);
            }
            SessionsChanged?.Invoke();
        });
    }

    private void OnTrackedVolumeChanged(AudioSessionService.IAudioSessionControl ctrl, AudioSessionService.ISimpleAudioVolume simpleVol, string appKey, float newVolume, bool newMute, Guid eventContext)
    {
        if (_disposed) return;
        if (eventContext == AudioSessionService.MochiDockEventContext) return;
        if (IsEditing(appKey)) return;
        if (!TryGetLock(appKey, out var target)) return;

        int pct = AudioMixer.ScalarToPercent(newVolume);
        if (!AppVolumePolicy.NeedsEnforcement(pct, newMute, target)) return;

        ThreadPool.QueueUserWorkItem(_ =>
        {
            if (_disposed || IsEditing(appKey)) return;
            lock (_comSerial)
            {
                if (_disposed || !TryGetLock(appKey, out var latest)) return;
                if (!_tracked.Any(t => ReferenceEquals(t.Control, ctrl))) return;
                EnforceSingleSession(simpleVol, appKey, latest);
            }
            SessionsChanged?.Invoke();
        });
    }

    private void OnTrackedSessionEnded(AudioSessionService.IAudioSessionControl ctrl)
    {
        if (_disposed) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            lock (_comSerial)
            {
                for (int i = _tracked.Count - 1; i >= 0; i--)
                {
                    if (!ReferenceEquals(_tracked[i].Control, ctrl)) continue;
                    var item = _tracked[i];
                    _tracked.RemoveAt(i);
                    try { item.Control.UnregisterAudioSessionNotification(item.Events); } catch { }
                    try { Marshal.ReleaseComObject(item.Control); } catch { }
                    break;
                }
            }
            SessionsChanged?.Invoke();
        });
    }

    private void TeardownComLocked()
    {
        foreach (var t in _tracked)
        {
            try { t.Control.UnregisterAudioSessionNotification(t.Events); } catch { }
            try { Marshal.ReleaseComObject(t.Control); } catch { }
        }
        _tracked.Clear();

        foreach (var m in _managers)
        {
            try { m.Manager.UnregisterSessionNotification(m.Callback); } catch { }
            try { Marshal.ReleaseComObject(m.Manager); } catch { }
        }
        _managers.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _audioEndpoints.DefaultPlaybackDeviceChanged -= OnDefaultDeviceChanged;
        SessionsChanged = null;

        var work = Task.Run(() =>
        {
            lock (_comSerial) TeardownComLocked();
        });
        try { work.Wait(1000); } catch { }
    }

    private sealed record ManagerRegistration(AudioSessionService.IAudioSessionManager2 Manager, SessionCreationCallback Callback);
    private sealed record TrackedSession(AudioSessionService.IAudioSessionControl Control, SessionEventsCallback Events, string AppKey);

    private sealed class SessionCreationCallback(AppVolumeGuardService owner) : AudioSessionService.IAudioSessionNotification
    {
        public int OnSessionCreated(AudioSessionService.IAudioSessionControl newSession)
        {
            if (newSession != null) owner.OnSessionCreatedAsync(newSession);
            return 0;
        }
    }

    private sealed class SessionEventsCallback(
        AppVolumeGuardService owner,
        AudioSessionService.IAudioSessionControl control,
        AudioSessionService.ISimpleAudioVolume simpleVol,
        string appKey) : AudioSessionService.IAudioSessionEvents
    {
        public int OnDisplayNameChanged(string newDisplayName, ref Guid eventContext) => 0;
        public int OnIconPathChanged(string newIconPath, ref Guid eventContext) => 0;

        public int OnSimpleVolumeChanged(float newVolume, bool newMute, ref Guid eventContext)
        {
            owner.OnTrackedVolumeChanged(control, simpleVol, appKey, newVolume, newMute, eventContext);
            return 0;
        }

        public int OnChannelVolumeChanged(uint channelCount, IntPtr newChannelVolumeArray, uint changedChannel, ref Guid eventContext) => 0;
        public int OnGroupingParamChanged(ref Guid newGroupingParam, ref Guid eventContext) => 0;

        public int OnStateChanged(int newState)
        {
            if (newState == AudioSessionService.AudioSessionStateExpired)
                owner.OnTrackedSessionEnded(control);
            return 0;
        }

        public int OnSessionDisconnected(int disconnectReason)
        {
            owner.OnTrackedSessionEnded(control);
            return 0;
        }
    }
}
