using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Writes a brightness preset to every display that answers, without the Controls card. Slow (WMI and DDC/CI): call it on a worker thread.</summary>
public static class BrightnessPresetWriter
{
    public const string BuiltInName = "Built-in display";

    /// <summary>False when no display could be set. A single display that does not answer is only logged.</summary>
    public static bool Apply(BrightnessPreset preset)
    {
        bool any = false;
        void Written(string name, bool ok)
        {
            any |= ok;
            if (!ok) AppLog.Warn("Scenes", $"{name} did not take the brightness preset.");
        }

        if (QuickControlsService.ReadBrightness() is not null)
            Written(BuiltInName, QuickControlsService.SetBrightness(BrightnessPresets.LevelFor(preset, BuiltInName).Brightness));

        using var monitors = new ExternalMonitorService();
        foreach (var display in monitors.Scan())
        {
            var (brightness, contrast) = BrightnessPresets.LevelFor(preset, display.Name);
            if (display.Brightness is not null) Written(display.Name, monitors.SetBrightness(display.Id, brightness));
            if (contrast is { } level && display.Contrast is not null) Written(display.Name, monitors.SetContrast(display.Id, level));
        }
        return any;
    }
}
