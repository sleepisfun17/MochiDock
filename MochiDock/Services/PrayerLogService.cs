using System.IO;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Keeps the optional prayer log in <c>%LocalAppData%\MochiDock\prayer-log.json</c>. Never exported or sent anywhere. UI thread only.</summary>
public sealed class PrayerLogService
{
    private readonly string _path;
    public PrayerLogData Data { get; }

    public PrayerLogService() : this(Path.Combine(AppDataPaths.Local, "prayer-log.json")) { }

    public PrayerLogService(string path)
    {
        _path = path;
        Data = PrayerLog.Clean(AtomicJsonStore.Load(path, () => new PrayerLogData()).Value);
    }

    public void Save()
    {
        try { AtomicJsonStore.Save(_path, Data); }
        catch (Exception ex) { AppLog.Warn("PrayerLog", ex); }
    }
}
