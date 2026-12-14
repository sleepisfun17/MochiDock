using System;
using System.IO;
using System.Text.Json;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Persists Ramadan and qadha fasting records in <c>%LocalAppData%\MochiDock\fasting.json</c>.</summary>
public sealed class FastingService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;
    private FastingData _data;

    public FastingService() : this(Path.Combine(AppDataPaths.Local, "fasting.json")) { }

    public FastingService(string path)
    {
        _path = path;
        _data = Load();
    }

    public FastingData Data => _data;

    public void Save()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_data, JsonOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Fasting", ex);
        }
    }

    private FastingData Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var loaded = JsonSerializer.Deserialize<FastingData>(File.ReadAllText(_path));
                if (loaded != null)
                {
                    loaded.RamadanDays ??= new(StringComparer.Ordinal);
                    loaded.QadhaDays ??= new(StringComparer.Ordinal);
                    loaded.PinnedDays ??= new(StringComparer.Ordinal);
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Fasting", ex);
        }
        return new FastingData();
    }
}
