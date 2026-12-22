using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// The small switches on the Controls tab that are not radios or displays: the default microphone's mute, Windows' light/dark mode and the
/// mobile hotspot. Everything here is stateless (each call opens what it needs and releases it), so the card owns nothing to dispose.
/// </summary>
public static class SystemTogglesService
{
    // ---- Microphone mute -------------------------------------------------------------------------------------------------------------
    /// <summary>True when the default microphone is muted, false when it is live, null when there is no microphone (<see cref="MicMute"/>).</summary>
    public static bool? GetMicMuted() =>
        WithMicrophones(all => MicMute.Combine(all.Select(m => m.GetMute(out bool muted) >= 0 ? muted : (bool?)null).OfType<bool>().ToList()));

    public static bool SetMicMuted(bool muted) =>
        WithMicrophones(all => all.Count == 0 ? null : all.Select(m => { var none = Guid.Empty; return m.SetMute(muted, ref none) >= 0; }).ToList().TrueForAll(done => done)) == true;

    /// <summary>The default microphone for calls and the one for everything else: one item when they are the same. The caller releases them.</summary>
    internal static List<AudioEndpointService.IAudioEndpointVolume> OpenMicrophones(AudioEndpointService.IMMDeviceEnumerator enumerator)
    {
        var found = new List<AudioEndpointService.IAudioEndpointVolume>();
        var ids = new HashSet<string>();
        foreach (var role in new[] { ERole.eCommunications, ERole.eConsole })
        {
            if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, role, out var device) < 0 || device == null) continue;
            try
            {
                if (device.GetId(out string id) < 0 || !ids.Add(id)) continue;
                var iid = typeof(AudioEndpointService.IAudioEndpointVolume).GUID;
                if (device.Activate(ref iid, 1 /* CLSCTX_INPROC_SERVER */, IntPtr.Zero, out var obj) >= 0 && obj is AudioEndpointService.IAudioEndpointVolume volume) found.Add(volume);
            }
            finally { try { Marshal.ReleaseComObject(device); } catch { } }
        }
        return found;
    }

    private static bool? WithMicrophones(Func<List<AudioEndpointService.IAudioEndpointVolume>, bool?> action)
    {
        AudioEndpointService.IMMDeviceEnumerator? enumerator = null;
        List<AudioEndpointService.IAudioEndpointVolume> microphones = [];
        try
        {
            enumerator = AudioEndpointService.CreateDeviceEnumerator();
            microphones = OpenMicrophones(enumerator);
            return action(microphones);
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); return null; }
        finally
        {
            foreach (var microphone in microphones) try { Marshal.ReleaseComObject(microphone); } catch { }
            if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch { }
        }
    }

    // ---- Light / dark mode -----------------------------------------------------------------------------------------------------------
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>True for light mode for apps, false for dark; light when Windows has no value yet.</summary>
    public static bool GetLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is not int v || v != 0;
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); return true; }
    }

    /// <summary>Switches apps and the system (taskbar, Start) together, like Settings > Personalization > Colors, and tells open windows.</summary>
    public static bool SetLightTheme(bool light)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(PersonalizeKey);
            int value = light ? 1 : 0;
            key.SetValue("AppsUseLightTheme", value, RegistryValueKind.DWord);
            key.SetValue("SystemUsesLightTheme", value, RegistryValueKind.DWord);
            NativeMethods.SendMessageTimeout(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero, "ImmersiveColorSet", 0x2 /* SMTO_ABORTIFHUNG */, 1000, out _);
            return true;
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); return false; }
    }

    // ---- Mobile hotspot --------------------------------------------------------------------------------------------------------------
    /// <summary>Off or On when the PC can share its connection, Unavailable when it has no internet connection to share (or cannot tether).</summary>
    public static QuickRadioStatus GetHotspot()
    {
        var manager = CreateTetheringManager();
        if (manager == null) return QuickRadioStatus.Unavailable;
        return manager.TetheringOperationalState == TetheringOperationalState.On ? QuickRadioStatus.On : QuickRadioStatus.Off;
    }

    public static async Task<bool> SetHotspotAsync(bool on)
    {
        var manager = CreateTetheringManager();
        if (manager == null) return false;
        try
        {
            var result = on ? await manager.StartTetheringAsync() : await manager.StopTetheringAsync();
            return result.Status == TetheringOperationStatus.Success;
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); return false; }
    }

    private static NetworkOperatorTetheringManager? CreateTetheringManager()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile == null) return null;
            if (NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile) != TetheringCapability.Enabled) return null;
            return NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); return null; }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
    }
}
