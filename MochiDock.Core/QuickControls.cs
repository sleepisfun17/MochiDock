namespace MochiDock.Core;

/// <summary>The radios the Controls tab can switch.</summary>
public enum QuickRadioKind { WiFi, Bluetooth }

/// <summary>What the PC reports for one radio: no such radio, off, on, or Windows refused access to it.</summary>
public enum QuickRadioStatus { Unavailable, Off, On, Denied }

/// <summary>Pure text and limits for the Controls tab (Wi-Fi, Bluetooth, built-in display brightness).</summary>
public static class QuickControlsPolicy
{
    public const int MinBrightness = 0;
    public const int MaxBrightness = 100;

    /// <summary>True when the switch can be used: the radio exists and Windows allows the app to change it.</summary>
    public static bool CanToggle(QuickRadioStatus status) => status is QuickRadioStatus.On or QuickRadioStatus.Off;

    public static string RadioLabel(QuickRadioKind kind) => kind == QuickRadioKind.WiFi ? "Wi-Fi" : "Bluetooth";

    public static string RadioStatusText(QuickRadioStatus status) => status switch
    {
        QuickRadioStatus.On => "On",
        QuickRadioStatus.Off => "Off",
        QuickRadioStatus.Denied => "Blocked by Windows",
        _ => "Not available",
    };

    /// <summary>The brightness as a whole percent in 0 to 100 (rounded, NaN counts as 0).</summary>
    public static int ClampBrightness(double value) =>
        double.IsNaN(value) ? MinBrightness : (int)Math.Clamp(Math.Round(value), MinBrightness, MaxBrightness);

    /// <summary>"60%", or the reason there is no slider when the PC has no built-in display.</summary>
    public static string BrightnessText(int? percent) => percent is { } p ? $"{ClampBrightness(p)}%" : "No built-in display";

    /// <summary>The note under the displays list: empty when something can be adjusted, otherwise why nothing is listed.</summary>
    public static string DisplaysHint(int count) => count > 0 ? "" : "No adjustable display found. External monitors need DDC/CI turned on in their own menu.";

    /// <summary>The hint under the brightness slider: external monitors need DDC/CI, which PowerToys already covers.</summary>
    public static string BrightnessHint(int? percent) => percent is null
        ? "External monitors are not controlled here; PowerToys can do that."
        : "Built-in display only. External monitors: use PowerToys.";
}

/// <summary>
/// One display the Controls tab can adjust. <see cref="Brightness"/> and <see cref="Contrast"/> are whole percents, or null when the
/// display does not answer that control. <see cref="Id"/> is stable while the card is open (the built-in panel is <see cref="BuiltInId"/>).
/// </summary>
public sealed record DisplayControlInfo(string Id, string Name, bool IsBuiltIn, int? Brightness, int? Contrast)
{
    public const string BuiltInId = "builtin";
}

/// <summary>Conversions for DDC/CI monitor controls (VESA MCCS): a feature has a current and a maximum raw value, not a percent.</summary>
public static class DdcPolicy
{
    /// <summary>VCP feature codes (MCCS): luminance and contrast.</summary>
    public const byte BrightnessCode = 0x10;
    public const byte ContrastCode = 0x12;
    /// <summary>VCP power mode (MCCS) with its values for on and off. Off (4) is the state the monitor can leave on a command; 5 is not.</summary>
    public const byte PowerCode = 0xD6;
    public const uint PowerOn = 1;
    public const uint PowerOff = 4;

    /// <summary>The raw value as a whole percent of the monitor's maximum. A monitor reporting no range (max 0) is not usable: null.</summary>
    public static int? ToPercent(uint current, uint max)
    {
        if (max == 0) return null;
        return (int)Math.Clamp(Math.Round(100.0 * Math.Min(current, max) / max), 0, 100);
    }

    /// <summary>The raw value for a percent, rounded to the nearest step and never above the monitor's maximum.</summary>
    public static uint ToRaw(int percent, uint max) =>
        (uint)Math.Clamp(Math.Round(QuickControlsPolicy.ClampBrightness(percent) / 100.0 * max), 0, max);

    /// <summary>
    /// The name shown for a monitor. Windows often reports "Generic PnP Monitor" or nothing, so those become "Monitor N"
    /// (just "Monitor" when it is the only one).
    /// </summary>
    public static string DisplayName(string? description, int index, int total)
    {
        string d = (description ?? "").Trim();
        if (d.Length > 0 && !d.StartsWith("Generic", StringComparison.OrdinalIgnoreCase)) return d;
        return total <= 1 ? "Monitor" : $"Monitor {index + 1}";
    }
}

/// <summary>The words on the Controls tab's toggle tiles besides the radios.</summary>
public static class QuickToggleText
{
    public static string Microphone(bool muted) => muted ? "Muted" : "Live";
    public static string Theme(bool light) => light ? "Light" : "Dark";
}

/// <summary>One monitor's levels inside a preset, matched to a display by its name.</summary>
public sealed class DisplayLevel
{
    public string Name { get; set; } = "";
    public int Brightness { get; set; } = 50;
    public int? Contrast { get; set; }
}

/// <summary>
/// A named set of display levels the Controls tab applies in one click. <see cref="Displays"/> holds each monitor's own levels;
/// <see cref="Brightness"/> and <see cref="Contrast"/> are the first display's, used for a monitor the preset does not name
/// (and by presets saved before per-monitor levels existed).
/// </summary>
public sealed class BrightnessPreset
{
    public string Name { get; set; } = "";
    public int Brightness { get; set; } = 50;
    /// <summary>Null leaves each display's contrast alone.</summary>
    public int? Contrast { get; set; }
    public List<DisplayLevel> Displays { get; set; } = [];
}

public static class BrightnessPresets
{
    public const int MaxCount = 6;
    public const int MaxNameLength = 12;
    public const int MaxDisplays = 8;
    /// <summary>How far a slider may sit from a preset's level and still count as that preset.</summary>
    public const int MatchTolerance = 2;

    public static List<BrightnessPreset> Defaults() =>
    [
        new() { Name = "Day", Brightness = 80 },
        new() { Name = "Night", Brightness = 30 },
        new() { Name = "Movie", Brightness = 50 },
    ];

    /// <summary>Cleans a stored list: trims names, clamps levels, drops blanks and duplicates, caps the count. An empty result falls back to the defaults.</summary>
    public static List<BrightnessPreset> Normalize(IEnumerable<BrightnessPreset>? stored)
    {
        var result = new List<BrightnessPreset>();
        foreach (var p in stored ?? [])
        {
            if (p is null) continue;
            var name = (p.Name ?? "").Trim();
            if (name.Length == 0) continue;
            if (name.Length > MaxNameLength) name = name[..MaxNameLength];
            if (result.Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
            var displays = new List<DisplayLevel>();
            foreach (var d in p.Displays ?? [])
            {
                var displayName = (d?.Name ?? "").Trim();
                if (d is null || displayName.Length == 0 || displays.Any(x => string.Equals(x.Name, displayName, StringComparison.OrdinalIgnoreCase))) continue;
                displays.Add(new DisplayLevel
                {
                    Name = displayName,
                    Brightness = QuickControlsPolicy.ClampBrightness(d.Brightness),
                    Contrast = d.Contrast is { } dc ? QuickControlsPolicy.ClampBrightness(dc) : null,
                });
                if (displays.Count == MaxDisplays) break;
            }
            result.Add(new BrightnessPreset
            {
                Name = name,
                Brightness = QuickControlsPolicy.ClampBrightness(p.Brightness),
                Contrast = p.Contrast is { } c ? QuickControlsPolicy.ClampBrightness(c) : null,
                Displays = displays,
            });
            if (result.Count == MaxCount) break;
        }
        return result.Count > 0 ? result : Defaults();
    }

    /// <summary>The levels a preset sets on the named display: its own entry, or the preset's general levels when it has none for that display.</summary>
    public static (int Brightness, int? Contrast) LevelFor(BrightnessPreset preset, string displayName)
    {
        var own = preset.Displays.FirstOrDefault(d => string.Equals(d.Name, displayName, StringComparison.OrdinalIgnoreCase));
        return own != null ? (own.Brightness, own.Contrast) : (preset.Brightness, preset.Contrast);
    }

    /// <summary>What a preset sets on one display: its contrast only when the display has an adjustable one.</summary>
    public static (int Brightness, int? Contrast) LevelsToWrite(BrightnessPreset preset, string displayName, bool hasContrast)
    {
        var (brightness, contrast) = LevelFor(preset, displayName);
        return (brightness, hasContrast ? contrast : null);
    }

    /// <summary>True when every given display is within <see cref="MatchTolerance"/> of what the preset would set on it.</summary>
    public static bool Matches(BrightnessPreset preset, IReadOnlyList<(string Name, int Brightness, int? Contrast)> current)
    {
        if (current.Count == 0) return false;
        foreach (var (name, brightness, contrast) in current)
        {
            var (b, c) = LevelFor(preset, name);
            if (Math.Abs(brightness - b) > MatchTolerance) return false;
            if (c is { } wantedContrast && contrast is { } haveContrast && Math.Abs(haveContrast - wantedContrast) > MatchTolerance) return false;
        }
        return true;
    }

    /// <summary>Stores the given levels in a preset: per display, and the first display's as the general levels.</summary>
    public static void Record(BrightnessPreset preset, IReadOnlyList<(string Name, int Brightness, int? Contrast)> current)
    {
        if (current.Count == 0) return;
        preset.Brightness = current[0].Brightness;
        preset.Contrast = current[0].Contrast;
        preset.Displays = current.Take(MaxDisplays).Select(d => new DisplayLevel { Name = d.Name, Brightness = d.Brightness, Contrast = d.Contrast }).ToList();
    }

    public static string Summary(BrightnessPreset p)
    {
        if (p.Displays.Count > 1)
            return string.Join(", ", p.Displays.Select(d => d.Contrast is { } c ? $"{d.Name} {d.Brightness}% / {c}%" : $"{d.Name} {d.Brightness}%"));
        return p.Contrast is { } contrast ? $"Brightness {p.Brightness}%, contrast {contrast}%" : $"Brightness {p.Brightness}%";
    }
}