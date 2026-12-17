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
public sealed record DisplayControlInfo(string Id, string Name, bool IsBuiltIn, int? Brightness, int? Contrast, uint? InputSource = null)
{
    public const string BuiltInId = "builtin";
}

/// <summary>Conversions for DDC/CI monitor controls (VESA MCCS): a feature has a current and a maximum raw value, not a percent.</summary>
public static class DdcPolicy
{
    /// <summary>VCP feature codes (MCCS): luminance and contrast.</summary>
    public const byte BrightnessCode = 0x10;
    public const byte ContrastCode = 0x12;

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

/// <summary>One choice in a monitor's input-source list: the MCCS value and the name shown for it.</summary>
public sealed record DdcInputOption(uint Value, string Name);

/// <summary>
/// Input-source switching over DDC/CI (VCP feature 0x60). Monitors do not all number their inputs the same way, so the list comes from
/// the monitor's own capabilities string when it answers; otherwise the common values are offered.
/// </summary>
public static class DdcInputs
{
    public const byte Code = 0x60;

    /// <summary>The usual MCCS inputs, offered when the monitor does not report its own list.</summary>
    public static IReadOnlyList<uint> Common { get; } = [0x0F, 0x10, 0x11, 0x12];

    public static string Name(uint value) => value switch
    {
        0x01 => "VGA 1",
        0x02 => "VGA 2",
        0x03 => "DVI 1",
        0x04 => "DVI 2",
        0x0F => "DisplayPort 1",
        0x10 => "DisplayPort 2",
        0x11 => "HDMI 1",
        0x12 => "HDMI 2",
        0x13 => "HDMI 3",
        0x1B => "USB-C",
        _ => $"Input 0x{value:X2}",
    };

    /// <summary>
    /// The input values a capabilities string lists, for example "...vcp(02 10 60(11 12 0F) 62)..." gives 0x11, 0x12, 0x0F.
    /// Empty when the string has no 0x60 entry or cannot be read.
    /// </summary>
    public static IReadOnlyList<uint> ParseSupported(string? capabilities)
    {
        if (string.IsNullOrEmpty(capabilities)) return [];
        int start = capabilities.IndexOf("vcp(", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return [];
        int i = start + 4;
        int depth = 1;
        string token = "";
        while (i < capabilities.Length && depth > 0)
        {
            char c = capabilities[i];
            if (depth == 1)
            {
                if (Uri.IsHexDigit(c)) { token += c; i++; continue; }
                if (c == '(' && token.Equals("60", StringComparison.OrdinalIgnoreCase))
                    return ReadValues(capabilities, i + 1);
                if (c == '(') depth++;
                else if (c == ')') depth--;
                token = "";
            }
            else
            {
                if (c == '(') depth++;
                else if (c == ')') depth--;
            }
            i++;
        }
        return [];
    }

    private static List<uint> ReadValues(string text, int from)
    {
        var values = new List<uint>();
        foreach (var part in text[from..].Split(')')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (uint.TryParse(part, System.Globalization.NumberStyles.HexNumber, null, out var v) && !values.Contains(v)) values.Add(v);
        return values;
    }

    /// <summary>The list to show: the supported values (or the common ones) with the current input always included and named.</summary>
    public static IReadOnlyList<DdcInputOption> Options(IReadOnlyList<uint> supported, uint? current)
    {
        var values = (supported.Count > 0 ? supported : Common).ToList();
        if (current is { } c && !values.Contains(c)) values.Add(c);
        return values.Select(v => new DdcInputOption(v, Name(v))).ToList();
    }
}

/// <summary>The words on the Controls tab's toggle tiles besides the radios.</summary>
public static class QuickToggleText
{
    public static string Microphone(bool muted) => muted ? "Muted" : "Live";
    public static string Theme(bool light) => light ? "Light" : "Dark";
}

/// <summary>A named brightness (and optional contrast) level that the Controls tab applies to every display at once.</summary>
public sealed class BrightnessPreset
{
    public string Name { get; set; } = "";
    public int Brightness { get; set; } = 50;
    /// <summary>Null leaves each display's contrast alone.</summary>
    public int? Contrast { get; set; }
}

public static class BrightnessPresets
{
    public const int MaxCount = 6;
    public const int MaxNameLength = 12;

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
            result.Add(new BrightnessPreset
            {
                Name = name,
                Brightness = QuickControlsPolicy.ClampBrightness(p.Brightness),
                Contrast = p.Contrast is { } c ? QuickControlsPolicy.ClampBrightness(c) : null,
            });
            if (result.Count == MaxCount) break;
        }
        return result.Count > 0 ? result : Defaults();
    }

    public static string Summary(BrightnessPreset p) =>
        p.Contrast is { } c ? $"Brightness {p.Brightness}%, contrast {c}%" : $"Brightness {p.Brightness}%";
}
