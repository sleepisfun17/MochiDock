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

    /// <summary>The hint under the brightness slider: external monitors need DDC/CI, which PowerToys already covers.</summary>
    public static string BrightnessHint(int? percent) => percent is null
        ? "External monitors are not controlled here; PowerToys can do that."
        : "Built-in display only. External monitors: use PowerToys.";
}
