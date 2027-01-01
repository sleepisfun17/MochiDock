using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Clean-room Windows Core Audio per-application session reader and volume/mute controller
/// using <c>IAudioSessionManager2</c> on the default render endpoints (<c>eMultimedia</c> and <c>eCommunications</c>).
/// Resolves Store/MSIX Package Family Names so apps like WhatsApp keep a stable identity across updates and restarts.
/// </summary>
public sealed class AudioSessionService
{
    internal const uint CLSCTX_ALL = 23;
    internal const int AudioSessionStateExpired = 2;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;

    /// <summary>
    /// Event context passed to <c>ISimpleAudioVolume</c> whenever MochiDock changes a session's volume or mute,
    /// so <see cref="AppVolumeGuardService"/> recognizes MochiDock's own writes and ignores them.
    /// </summary>
    public static readonly Guid MochiDockEventContext = new("7B63D4E1-39C4-4F0F-9D4A-5F3B781E9C21");

    internal static readonly Guid IID_IAudioSessionManager2 = typeof(IAudioSessionManager2).GUID;
    internal static readonly ERole[] Roles = [ERole.eMultimedia, ERole.eCommunications];

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFamilyName(IntPtr hProcess, ref uint packageFamilyNameLength, StringBuilder? packageFamilyName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr SessionControl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr AudioVolume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        [PreserveSig] int RegisterSessionNotification(IAudioSessionNotification SessionNotification);
        [PreserveSig] int UnregisterSessionNotification(IAudioSessionNotification SessionNotification);
        [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionID, IntPtr duckNotification);
        [PreserveSig] int UnregisterDuckNotification(IntPtr duckNotification);
    }

    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionNotification
    {
        [PreserveSig] int OnSessionCreated(IAudioSessionControl NewSession);
    }

    [ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEvents
    {
        [PreserveSig] int OnDisplayNameChanged([MarshalAs(UnmanagedType.LPWStr)] string NewDisplayName, ref Guid EventContext);
        [PreserveSig] int OnIconPathChanged([MarshalAs(UnmanagedType.LPWStr)] string NewIconPath, ref Guid EventContext);
        [PreserveSig] int OnSimpleVolumeChanged(float NewVolume, [MarshalAs(UnmanagedType.Bool)] bool NewMute, ref Guid EventContext);
        [PreserveSig] int OnChannelVolumeChanged(uint ChannelCount, IntPtr NewChannelVolumeArray, uint ChangedChannel, ref Guid EventContext);
        [PreserveSig] int OnGroupingParamChanged(ref Guid NewGroupingParam, ref Guid EventContext);
        [PreserveSig] int OnStateChanged(int NewState);
        [PreserveSig] int OnSessionDisconnected(int DisconnectReason);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int SessionCount);
        [PreserveSig] int GetSession(int SessionCount, out IAudioSessionControl Session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl
    {
        [PreserveSig] int GetState(out int pRetVal);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetGroupingParam(out Guid pRetVal);
        [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IAudioSessionEvents NewNotifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IAudioSessionEvents NewNotifications);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int pRetVal);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetGroupingParam(out Guid pRetVal);
        [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IAudioSessionEvents NewNotifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IAudioSessionEvents NewNotifications);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int GetProcessId(out uint pRetVal);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float fLevel, ref Guid EventContext);
        [PreserveSig] int GetMasterVolume(out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    internal readonly record struct SessionMetadata(
        string GroupKey,
        string DisplayName,
        bool IsSystemSounds,
        uint ProcessId,
        string? ExePath,
        string? SessionIconPath);

    internal static SessionMetadata ReadMetadata(IAudioSessionControl ctrl, IAudioSessionControl2 ctrl2)
    {
        bool isSystem = ctrl2.IsSystemSoundsSession() == 0;
        uint pid = 0;
        ctrl2.GetProcessId(out pid);
        ctrl.GetDisplayName(out string? displayName);
        ctrl.GetIconPath(out string? iconPath);

        string? procName = null;
        string? pkgFamily = null;
        string? exePath = null;
        if (!isSystem && pid > 0)
        {
            (procName, pkgFamily, exePath) = InspectProcess(pid);
        }

        string key = AppVolumePolicy.BuildAppKey(isSystem, pkgFamily, procName, pid);
        string label = AudioMixer.NormalizeAppName(displayName, procName, isSystem);
        return new SessionMetadata(key, label, isSystem, pid, exePath, iconPath);
    }

    private static (string? ProcessName, string? PackageFamilyName, string? ExePath) InspectProcess(uint pid)
    {
        string? procName = null;
        string? pkgFamily = null;
        string? exePath = null;

        IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc != IntPtr.Zero)
        {
            try
            {
                uint pfnLen = 0;
                if (GetPackageFamilyName(hProc, ref pfnLen, null) == ERROR_INSUFFICIENT_BUFFER && pfnLen > 1 && pfnLen <= 256)
                {
                    var sb = new StringBuilder((int)pfnLen);
                    if (GetPackageFamilyName(hProc, ref pfnLen, sb) == 0 && sb.Length > 0)
                        pkgFamily = sb.ToString();
                }

                uint pathLen = 1024;
                var pathBuf = new StringBuilder((int)pathLen);
                if (QueryFullProcessImageNameW(hProc, 0, pathBuf, ref pathLen) && pathLen > 0)
                {
                    exePath = pathBuf.ToString();
                    procName = System.IO.Path.GetFileNameWithoutExtension(exePath);
                }
            }
            catch { }
            finally
            {
                CloseHandle(hProc);
            }
        }

        if (string.IsNullOrWhiteSpace(procName))
        {
            try { using var p = Process.GetProcessById((int)pid); procName = p.ProcessName; }
            catch { }
        }

        return (procName, pkgFamily, exePath);
    }

    /// <param name="meters">Gets the level meter of each session, replacing the ones it had.</param>
    public IReadOnlyList<AppAudioSessionInfo> GetSessions(IReadOnlySet<string>? pinnedKeys = null, AppAudioMeters? meters = null)
    {
        meters?.Clear();
        var grouped = new Dictionary<string, (string Name, float Volume, bool Muted, bool System, string? IconPath, uint Pid)>(StringComparer.OrdinalIgnoreCase);

        ForEachSession((ctrl2, simpleVol, meta) =>
        {
            meters?.Add(meta.GroupKey, ctrl2);
            if (simpleVol.GetMasterVolume(out float vol) != 0) vol = 1f;
            if (simpleVol.GetMute(out bool muted) != 0) muted = false;

            if (!grouped.ContainsKey(meta.GroupKey))
            {
                string? iconSource = !string.IsNullOrWhiteSpace(meta.ExePath) ? meta.ExePath : meta.SessionIconPath;
                grouped[meta.GroupKey] = (meta.DisplayName, vol, muted, meta.IsSystemSounds, iconSource, meta.ProcessId);
            }
        });

        var list = grouped.Select(kv => new AppAudioSessionInfo(
            kv.Key,
            kv.Value.Name,
            AudioMixer.ScalarToPercent(kv.Value.Volume),
            kv.Value.Muted,
            kv.Value.System)
        {
            IconPath = kv.Value.IconPath,
            ProcessId = kv.Value.Pid,
        });
        return AudioMixer.SortSessions(list, pinnedKeys);
    }

    public void SetGroupVolume(string groupKey, int percent)
    {
        float scalar = AudioMixer.PercentToScalar(percent);
        ForEachSession((_, simpleVol, meta) =>
        {
            if (string.Equals(meta.GroupKey, groupKey, StringComparison.OrdinalIgnoreCase))
            {
                var ctx = MochiDockEventContext;
                simpleVol.SetMasterVolume(scalar, ref ctx);
            }
        });
    }

    public void SetGroupMute(string groupKey, bool muted)
    {
        ForEachSession((_, simpleVol, meta) =>
        {
            if (string.Equals(meta.GroupKey, groupKey, StringComparison.OrdinalIgnoreCase))
            {
                var ctx = MochiDockEventContext;
                simpleVol.SetMute(muted, ref ctx);
            }
        });
    }

    /// <summary>Applies a volume and mute lock to all currently active sessions matching <paramref name="locks"/>.</summary>
    public void EnforceLocks(IReadOnlyDictionary<string, AppVolumeLock> locks)
    {
        if (locks.Count == 0) return;
        ForEachSession((_, simpleVol, meta) =>
        {
            if (!locks.TryGetValue(meta.GroupKey, out var target)) return;
            if (simpleVol.GetMasterVolume(out float vol) != 0) vol = 1f;
            if (simpleVol.GetMute(out bool muted) != 0) muted = false;
            int currentPct = AudioMixer.ScalarToPercent(vol);
            if (!AppVolumePolicy.NeedsEnforcement(currentPct, muted, target)) return;

            var ctx = MochiDockEventContext;
            if (currentPct != target.VolumePercent)
                simpleVol.SetMasterVolume(AudioMixer.PercentToScalar(target.VolumePercent), ref ctx);
            if (muted != target.IsMuted)
                simpleVol.SetMute(target.IsMuted, ref ctx);
        });
    }

    private delegate void SessionVisitor(
        IAudioSessionControl2 ctrl2,
        ISimpleAudioVolume volume,
        SessionMetadata meta);

    private static void ForEachSession(SessionVisitor visitor)
    {
        var seenDeviceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        AudioEndpointService.IMMDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = AudioEndpointService.CreateDeviceEnumerator();
            foreach (var role in Roles)
            {
                AudioEndpointService.IMMDevice? device = null;
                IAudioSessionManager2? manager = null;
                IAudioSessionEnumerator? sessionEnum = null;
                try
                {
                    int hrDevice = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, role, out device);
                    if (hrDevice != 0 || device == null) continue;

                    if (device.GetId(out string? devId) == 0 && !string.IsNullOrWhiteSpace(devId) && !seenDeviceIds.Add(devId))
                        continue;

                    Guid iid = IID_IAudioSessionManager2;
                    int hrActivate = device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object mgrObj);
                    if (hrActivate != 0 || mgrObj is not IAudioSessionManager2 mgr)
                    {
                        AppLog.Warn("AudioSession", $"Activate(IAudioSessionManager2) failed for {role}: 0x{hrActivate:X8}");
                        continue;
                    }
                    manager = mgr;

                    int hrEnum = manager.GetSessionEnumerator(out sessionEnum);
                    if (hrEnum != 0 || sessionEnum == null)
                    {
                        AppLog.Warn("AudioSession", $"GetSessionEnumerator failed for {role}: 0x{hrEnum:X8}");
                        continue;
                    }

                    if (sessionEnum.GetCount(out int count) != 0 || count <= 0)
                        continue;

                    for (int i = 0; i < count; i++)
                    {
                        IAudioSessionControl? ctrl = null;
                        try
                        {
                            if (sessionEnum.GetSession(i, out ctrl) != 0 || ctrl == null)
                                continue;

                            if (ctrl.GetState(out int state) == 0 && state == AudioSessionStateExpired)
                                continue;

                            if (ctrl is not IAudioSessionControl2 ctrl2 || ctrl is not ISimpleAudioVolume simpleVol)
                                continue;

                            var meta = ReadMetadata(ctrl, ctrl2);
                            visitor(ctrl2, simpleVol, meta);
                        }
                        catch { }
                        finally
                        {
                            if (ctrl != null) Marshal.ReleaseComObject(ctrl);
                        }
                    }
                }
                finally
                {
                    if (sessionEnum != null) Marshal.ReleaseComObject(sessionEnum);
                    if (manager != null) Marshal.ReleaseComObject(manager);
                    if (device != null) Marshal.ReleaseComObject(device);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("AudioSession", ex);
        }
        finally
        {
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
    }
}
