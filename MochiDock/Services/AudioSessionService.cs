using System.Diagnostics;
using System.Runtime.InteropServices;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Clean-room Windows Core Audio per-application session reader and volume/mute controller
/// using <c>IAudioSessionManager2</c> on the default render endpoint.
/// </summary>
public sealed class AudioSessionService
{
    private const uint CLSCTX_ALL = 23;
    private const int AudioSessionStateExpired = 2;
    private static readonly Guid IID_IAudioSessionManager2 = typeof(IAudioSessionManager2).GUID;
    private static readonly ERole[] s_roles = [ERole.eMultimedia, ERole.eCommunications];

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr SessionControl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr AudioVolume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        [PreserveSig] int RegisterSessionNotification(IntPtr SessionNotification);
        [PreserveSig] int UnregisterSessionNotification(IntPtr SessionNotification);
        [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionID, IntPtr duckNotification);
        [PreserveSig] int UnregisterDuckNotification(IntPtr duckNotification);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int SessionCount);
        [PreserveSig] int GetSession(int SessionCount, out IAudioSessionControl Session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        [PreserveSig] int GetState(out int pRetVal);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetGroupingParam(out Guid pRetVal);
        [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int pRetVal);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetGroupingParam(out Guid pRetVal);
        [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int GetProcessId(out uint pRetVal);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float fLevel, ref Guid EventContext);
        [PreserveSig] int GetMasterVolume(out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    public IReadOnlyList<AppAudioSessionInfo> GetSessions()
    {
        var grouped = new Dictionary<string, (string Name, float Volume, bool Muted, bool System)>(StringComparer.OrdinalIgnoreCase);

        ForEachSession((ctrl2, simpleVol, key, displayName, processName, isSystem) =>
        {
            if (simpleVol.GetMasterVolume(out float vol) != 0) vol = 1f;
            if (simpleVol.GetMute(out bool muted) != 0) muted = false;

            if (!grouped.ContainsKey(key))
            {
                string label = AudioMixer.NormalizeAppName(displayName, processName, isSystem);
                grouped[key] = (label, vol, muted, isSystem);
            }
        });

        var list = grouped.Select(kv => new AppAudioSessionInfo(
            kv.Key,
            kv.Value.Name,
            AudioMixer.ScalarToPercent(kv.Value.Volume),
            kv.Value.Muted,
            kv.Value.System));
        return AudioMixer.SortSessions(list);
    }

    public void SetGroupVolume(string groupKey, int percent)
    {
        float scalar = AudioMixer.PercentToScalar(percent);
        var ctx = Guid.Empty;
        ForEachSession((_, simpleVol, key, _, _, _) =>
        {
            if (string.Equals(key, groupKey, StringComparison.OrdinalIgnoreCase))
                simpleVol.SetMasterVolume(scalar, ref ctx);
        });
    }

    public void SetGroupMute(string groupKey, bool muted)
    {
        var ctx = Guid.Empty;
        ForEachSession((_, simpleVol, key, _, _, _) =>
        {
            if (string.Equals(key, groupKey, StringComparison.OrdinalIgnoreCase))
                simpleVol.SetMute(muted, ref ctx);
        });
    }

    private delegate void SessionVisitor(
        IAudioSessionControl2 ctrl2,
        ISimpleAudioVolume volume,
        string groupKey,
        string? displayName,
        string? processName,
        bool isSystemSounds);

    private static void ForEachSession(SessionVisitor visitor)
    {
        var seenDeviceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        AudioEndpointService.IMMDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = AudioEndpointService.CreateDeviceEnumerator();
            foreach (var role in s_roles)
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

                            bool isSystem = ctrl2.IsSystemSoundsSession() == 0;
                            uint pid = 0;
                            ctrl2.GetProcessId(out pid);
                            ctrl.GetDisplayName(out string? displayName);

                            string? procName = null;
                            if (!isSystem && pid > 0)
                            {
                                try { using var p = Process.GetProcessById((int)pid); procName = p.ProcessName; }
                                catch { }
                            }

                            string key = isSystem
                                ? "__system__"
                                : (!string.IsNullOrWhiteSpace(procName) ? procName.Trim().ToLowerInvariant() : $"pid:{pid}");

                            visitor(ctrl2, simpleVol, key, displayName, procName, isSystem);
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
