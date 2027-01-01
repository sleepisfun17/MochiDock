using System.IO;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Keeps the optional day log in <c>%LocalAppData%\MochiDock\day-log.json</c>. Never exported; it only leaves this PC when the user links it with other PCs or a phone. UI thread only.</summary>
public sealed class DayLogService
{
    private readonly string _path;
    public DayLogData Data { get; }
    /// <summary>How the file was found. Only one that was read whole says what the user did.</summary>
    public JsonLoadStatus LoadStatus { get; }
    /// <summary>False when the last save failed.</summary>
    public bool IsSaved { get; private set; } = true;
    public event Action? Changed;

    public DayLogService() : this(Path.Combine(AppDataPaths.Local, "day-log.json")) { }

    public DayLogService(string path)
    {
        _path = path;
        var loaded = AtomicJsonStore.Load(path, () => new DayLogData());
        (Data, LoadStatus) = (DayLog.Clean(loaded.Value), loaded.Status);
    }

    public void Save()
    {
        try { AtomicJsonStore.Save(_path, Data); IsSaved = true; }
        catch (Exception ex) { IsSaved = false; AppLog.Warn("DayLog", ex); }
        Changed?.Invoke();
    }

    /// <summary>A copy beside the file, before the log is joined with that of another PC.</summary>
    public void KeepCopy() { if (File.Exists(_path)) File.Copy(_path, _path + ".before-link", overwrite: true); }
}
