using System.Runtime.InteropServices;

namespace MochiDock.Services;

/// <summary>
/// The level meters of the apps in the App volume list, filled by <see cref="AudioSessionService.GetSessions"/>. A Windows audio session
/// also answers as a meter. Used on the UI thread only; <see cref="Clear"/> releases them.
/// </summary>
public sealed class AppAudioMeters
{
    private readonly Dictionary<string, List<AudioEndpointService.IAudioMeterInformation>> _meters = new(StringComparer.OrdinalIgnoreCase);

    internal void Add(string groupKey, object session)
    {
        // A wrapper of its own: the caller releases the session's.
        IntPtr unknown = Marshal.GetIUnknownForObject(session);
        object own;
        try { own = Marshal.GetUniqueObjectForIUnknown(unknown); }
        finally { Marshal.Release(unknown); }
        if (own is not AudioEndpointService.IAudioMeterInformation meter) { Marshal.ReleaseComObject(own); return; }
        if (!_meters.TryGetValue(groupKey, out var list)) _meters[groupKey] = list = [];
        list.Add(meter);
    }

    /// <summary>The loudest of the app's sessions right now, 0 to 1; 0 for an app that is gone.</summary>
    public float Peak(string groupKey)
    {
        float loudest = 0;
        if (_meters.TryGetValue(groupKey, out var list))
            foreach (var meter in list)
                try { if (meter.GetPeakValue(out float peak) == 0 && float.IsFinite(peak)) loudest = Math.Max(loudest, peak); }
                catch (Exception ex) when (ex is COMException or InvalidComObjectException or InvalidCastException) { }   // the app or its device just went away
        return loudest;
    }

    public void Clear()
    {
        foreach (var meter in _meters.Values.SelectMany(l => l)) Marshal.ReleaseComObject(meter);
        _meters.Clear();
    }
}
