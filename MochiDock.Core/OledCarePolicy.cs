using System;

namespace MochiDock.Core;

/// <summary>
/// OLED care for the compact dock (opt-in, Settings > Appearance): a tiny pixel shift so the pill's bright edges, text and icons do not
/// sit on the same pixels for hours, and a dim after a stretch without keyboard or mouse input. Pure so the timing and offsets are testable;
/// the dock window applies the results.
/// </summary>
public static class OledCarePolicy
{
    /// <summary>How often the pill moves to the next shift position.</summary>
    public static readonly TimeSpan ShiftInterval = TimeSpan.FromMinutes(3);

    /// <summary>Largest shift from the home position, in device pixels. Small enough not to be noticed, large enough to spread wear.</summary>
    public const int MaxShiftX = 3, MaxShiftY = 2;

    /// <summary>Opacity of the compact pill while dimmed.</summary>
    public const double DimOpacity = 0.4;

    /// <summary>Default minutes without input before the pill dims.</summary>
    public const int DefaultDimAfterMinutes = 5;

    /// <summary>Dim choices offered in settings; 0 means never dim.</summary>
    public static readonly int[] DimAfterChoices = [0, 2, 5, 10, 15];

    /// <summary>Snaps a saved dim delay to one of <see cref="DimAfterChoices"/> (old or hand-edited values fall back to the default).</summary>
    public static int NormalizeDimAfterMinutes(int minutes) =>
        Array.IndexOf(DimAfterChoices, minutes) >= 0 ? minutes : DefaultDimAfterMinutes;

    // One slow loop of whole-pixel positions around home (home included), so no position is held for long and the
    // average stays centred. Scaled per axis by the allowed range.
    private static readonly (double X, double Y)[] Orbit =
    [
        (0, 0), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1),
        (0.34, 0), (0.67, 0.5), (-0.34, 0.5), (-0.67, 0), (-0.34, -0.5), (0.34, -0.5),
    ];

    /// <summary>
    /// The shift for step <paramref name="step"/>, in whole device pixels. <paramref name="allowVertical"/> is false when the dock is
    /// attached to the top edge (Notch), where moving down would open a gap and moving up would clip the pill.
    /// </summary>
    public static (int X, int Y) ShiftForStep(int step, bool allowVertical)
    {
        var (x, y) = Orbit[((step % Orbit.Length) + Orbit.Length) % Orbit.Length];
        int px = (int)Math.Round(x * MaxShiftX, MidpointRounding.AwayFromZero);
        int py = allowVertical ? (int)Math.Round(y * MaxShiftY, MidpointRounding.AwayFromZero) : 0;
        return (px, py);
    }

    /// <summary>
    /// Whether the compact pill should be dimmed now. Never while the user is on the dock, while it is expanded or shows a notice,
    /// and never when the idle time is unknown (reported as zero).
    /// </summary>
    public static bool ShouldDim(bool enabled, int dimAfterMinutes, TimeSpan idle, bool dockInUse, bool noticeActive) =>
        enabled && dimAfterMinutes > 0 && !dockInUse && !noticeActive && idle >= TimeSpan.FromMinutes(dimAfterMinutes);
}
