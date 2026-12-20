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

    /// <summary>
    /// Whether the taskbar readout should be dimmed now: OLED care on, a dim delay chosen, idle long enough, and the pointer not on a strip.
    /// An unknown idle time (zero) never dims.
    /// </summary>
    public static bool ShouldDimTaskbar(bool enabled, int dimAfterMinutes, TimeSpan idle, bool pointerOnStrip) =>
        ShouldDim(enabled, dimAfterMinutes, idle, dockInUse: pointerOnStrip, noticeActive: false);

    /// <summary>
    /// Clamps a taskbar shift to the room around the drawn content, in device pixels: sideways to the reserved margin, up and down to the
    /// free rows above and below the content (a short or tall taskbar may have none).
    /// </summary>
    public static (int X, int Y) ClampTaskbarShift(int x, int y, int marginX, int slackTopPx, int slackBottomPx) =>
        (Math.Clamp(x, -Math.Max(0, marginX), Math.Max(0, marginX)),
         Math.Clamp(y, -Math.Max(0, slackTopPx), Math.Max(0, slackBottomPx)));

    /// <summary>
    /// Fill and border alpha of the taskbar prayer pill. Normal values are the established look; while dimmed the pill is calm
    /// (no border, no pulse) so a bright accent does not sit on the same pixels while the user is away.
    /// </summary>
    public static (byte Fill, byte Border) TaskbarPillAlpha(bool darkTaskbar, bool strong, bool dimmed)
    {
        byte calmFill = darkTaskbar ? (byte)56 : (byte)36;
        if (dimmed) return (calmFill, 0);
        return darkTaskbar
            ? (strong ? (byte)96 : calmFill, strong ? (byte)200 : (byte)110)
            : (strong ? (byte)64 : calmFill, strong ? (byte)180 : (byte)95);
    }
}

/// <summary>
/// The OLED state of one taskbar readout render: whether the sideways shift margin is reserved, the shift in device pixels and whether the
/// strip is dimmed. The margin does not depend on the step, so the strip width (and every placement computed from it) stays constant.
/// </summary>
public readonly record struct TaskbarOledFrame(bool Enabled, int ShiftX, int ShiftY, bool Dimmed)
{
    public static TaskbarOledFrame Off => default;

    /// <summary>Device pixels reserved on each side of the content for the shift.</summary>
    public int MarginX => Enabled ? OledCarePolicy.MaxShiftX : 0;
}
