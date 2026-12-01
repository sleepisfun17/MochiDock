using System.Text.Json;

namespace MochiDock.Core;

/// <summary>Persisted per-device charge and active-time history.</summary>
public sealed class DeviceBatteryHistoryEntry
{
    public DateTimeOffset? LastChargedUtc { get; set; }
    public DateTimeOffset? LastSeenUtc { get; set; }
    public double AwakeSeconds { get; set; }
    public int? LastKnownPercent { get; set; }
    public bool WasCharging { get; set; }
}

/// <summary>
/// Tracks per-device time since last charge and active awake time, and guards against
/// unfilled <c>0%</c> battery fields reported while a wireless device wakes from sleep.
/// </summary>
public sealed class DeviceBatteryTracker
{
    public const double MaxAwakeStepSeconds = 300;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private readonly Dictionary<string, DeviceBatteryHistoryEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Guards against unfilled <c>0%</c> fields: treats <c>0%</c> on a connected non-charging device as unknown (<c>null</c>)
    /// unless the device was already observed below 10%.
    /// </summary>
    public static int? SanitizePercent(int? percent, bool charging, bool connected, int? previousPercent)
    {
        if (percent is null) return null;
        int clamped = Math.Clamp(percent.Value, 0, 100);
        if (clamped == 0 && connected && !charging && (previousPercent is null || previousPercent >= 10))
            return null;
        return clamped;
    }

    public IReadOnlyList<DeviceBatteryReading> ProcessReadings(IReadOnlyList<DeviceBatteryReading> readings, DateTimeOffset now)
    {
        if (readings.Count == 0) return readings;

        var result = new List<DeviceBatteryReading>(readings.Count);
        foreach (var reading in readings)
        {
            if (!_entries.TryGetValue(reading.Key, out var entry))
            {
                entry = new DeviceBatteryHistoryEntry();
                _entries[reading.Key] = entry;
            }

            int? sanitized = SanitizePercent(reading.Percent, reading.Charging, reading.Connected, entry.LastKnownPercent);

            if (reading.Connected)
            {
                if (reading.Charging)
                {
                    entry.LastChargedUtc = now;
                    entry.AwakeSeconds = 0;
                    entry.WasCharging = true;
                }
                else
                {
                    if (entry.WasCharging)
                    {
                        entry.LastChargedUtc = now;
                        entry.AwakeSeconds = 0;
                        entry.WasCharging = false;
                    }
                    else if (sanitized is int cur && entry.LastKnownPercent is int prev && cur - prev >= 10)
                    {
                        entry.LastChargedUtc = now;
                        entry.AwakeSeconds = 0;
                    }
                    else if (entry.LastSeenUtc is { } lastSeen)
                    {
                        double dt = (now - lastSeen).TotalSeconds;
                        if (dt > 0 && dt <= MaxAwakeStepSeconds)
                            entry.AwakeSeconds += dt;
                    }
                }

                entry.LastSeenUtc = now;
                if (sanitized is int p)
                    entry.LastKnownPercent = p;
            }

            result.Add(sanitized == reading.Percent ? reading : reading with { Percent = sanitized });
        }

        return result;
    }

    public DeviceBatteryHistoryEntry? GetEntry(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || !_entries.TryGetValue(key, out var e)) return null;
        return new DeviceBatteryHistoryEntry
        {
            LastChargedUtc = e.LastChargedUtc,
            LastSeenUtc = e.LastSeenUtc,
            AwakeSeconds = e.AwakeSeconds,
            LastKnownPercent = e.LastKnownPercent,
            WasCharging = e.WasCharging,
        };
    }

    public string FormatSummary(string key, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(key) || !_entries.TryGetValue(key, out var e)) return "";

        var parts = new List<string>(2);
        string charged = FormatTimeSinceCharge(e.LastChargedUtc, now);
        if (charged.Length > 0) parts.Add(charged == "Just charged" ? charged : $"Charged {charged}");

        string awake = FormatAwakeTime(e.AwakeSeconds);
        if (awake.Length > 0) parts.Add($"{awake} awake");

        return string.Join(" · ", parts);
    }

    public static string FormatTimeSinceCharge(DateTimeOffset? lastChargedUtc, DateTimeOffset now)
    {
        if (lastChargedUtc is not { } charged) return "";
        var elapsed = now - charged;
        if (elapsed.TotalMinutes < 2) return "Just charged";
        if (elapsed.TotalMinutes < 60) return $"{(int)elapsed.TotalMinutes}m ago";
        if (elapsed.TotalHours < 24) return $"{(int)elapsed.TotalHours}h ago";
        return $"{(int)elapsed.TotalDays}d ago";
    }

    public static string FormatAwakeTime(double awakeSeconds)
    {
        if (awakeSeconds < 60) return "";
        var span = TimeSpan.FromSeconds(awakeSeconds);
        if (span.TotalHours < 1) return $"{span.Minutes}m";
        if (span.TotalDays < 1) return span.Minutes > 0 ? $"{(int)span.TotalHours}h {span.Minutes}m" : $"{(int)span.TotalHours}h";
        int days = (int)span.TotalDays;
        return span.Hours > 0 ? $"{days}d {span.Hours}h" : $"{days}d";
    }

    public string Serialize() => JsonSerializer.Serialize(_entries, JsonOptions);

    public void LoadJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<Dictionary<string, DeviceBatteryHistoryEntry>>(json);
            if (loaded == null) return;
            _entries.Clear();
            foreach (var kv in loaded)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null)
                    _entries[kv.Key] = kv.Value;
            }
        }
        catch (JsonException) { }
    }
}
