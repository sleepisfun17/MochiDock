using System;
using System.IO;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Persists Ramadan and qadha fasting records in <c>%LocalAppData%\MochiDock\fasting.json</c>.</summary>
public sealed class FastingService
{
    private readonly string _path;
    private readonly FastingData _data;

    public FastingService() : this(Path.Combine(AppDataPaths.Local, "fasting.json")) { }

    public FastingService(string path)
    {
        _path = path;
        _data = Load();
    }

    public FastingData Data => _data;
    /// <summary>How the file was found. Only one that was read whole says what the user did.</summary>
    public JsonLoadStatus LoadStatus { get; private set; }
    /// <summary>False when the last save failed.</summary>
    public bool IsSaved { get; private set; } = true;

    public void Save()
    {
        try { AtomicJsonStore.Save(_path, _data); IsSaved = true; }
        catch (Exception ex) { IsSaved = false; AppLog.Warn("Fasting", ex); }
    }

    /// <summary>A copy beside the file, before the records are joined with those of another PC.</summary>
    public void KeepCopy() { if (File.Exists(_path)) File.Copy(_path, _path + ".before-link", overwrite: true); }

    private FastingData Load()
    {
        var loaded = AtomicJsonStore.Load(_path, () => new FastingData());
        LoadStatus = loaded.Status;
        var data = loaded.Value;
        data.RamadanDays ??= new(StringComparer.Ordinal);
        data.QadhaDays ??= new(StringComparer.Ordinal);
        data.PinnedDays ??= new(StringComparer.Ordinal);
        return data;
    }
}
