namespace MochiDock.Core;

public enum DockVisibilityMode
{
    Always = 0,
    AutoHide = 1,
    AutoHideMaximized = 2,
    MascotOnly = 3,
    MinimalDot = 4,
}

public static class DockVisibilityPolicy
{
    public const double DefaultTopPeekZoneDip = 4.0;

    public static DockVisibilityMode Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return DockVisibilityMode.Always;

        return value.Trim().ToLowerInvariant() switch
        {
            "autohide" or "auto-hide" or "auto_hide" => DockVisibilityMode.AutoHide,
            "autohidemaximized" or "auto-hide-maximized" or "auto_hide_maximized" or "maximized" => DockVisibilityMode.AutoHideMaximized,
            "mascotonly" or "mascot-only" or "mascot_only" or "mascot" => DockVisibilityMode.MascotOnly,
            "minimaldot" or "minimal-dot" or "minimal_dot" or "dot" or "minimal" => DockVisibilityMode.MinimalDot,
            _ => DockVisibilityMode.Always,
        };
    }

    public static string Normalize(string? value) => Parse(value).ToString();

    public static bool ShouldUseMinimalDot(DockVisibilityMode mode, bool hasActiveAlert) =>
        mode == DockVisibilityMode.MinimalDot && !hasActiveAlert;

    public static bool ShouldHideCompactDock(
        DockVisibilityMode mode,
        bool isExpanded,
        bool isPeeking,
        bool isForegroundMaximized,
        bool isNoticeActive)
    {
        if (isExpanded || isPeeking || isNoticeActive)
            return false;

        return mode switch
        {
            DockVisibilityMode.Always => false,
            DockVisibilityMode.AutoHide => true,
            DockVisibilityMode.AutoHideMaximized => isForegroundMaximized,
            DockVisibilityMode.MascotOnly => true,
            DockVisibilityMode.MinimalDot => false,
            _ => false,
        };
    }

    public static bool IsCursorInTopPeekZone(
        double cursorDipX,
        double cursorDipY,
        double workLeftDip,
        double workTopDip,
        double workWidthDip,
        double zoneHeightDip = DefaultTopPeekZoneDip)
    {
        if (zoneHeightDip <= 0 || workWidthDip <= 0)
            return false;

        return cursorDipX >= workLeftDip
            && cursorDipX <= workLeftDip + workWidthDip
            && cursorDipY >= workTopDip
            && cursorDipY <= workTopDip + zoneHeightDip;
    }

    public static double? PresetHorizontalRatio(string? preset)
    {
        if (string.IsNullOrWhiteSpace(preset))
            return null;

        return preset.Trim().ToLowerInvariant() switch
        {
            "left" => 0.0,
            "center" or "centre" => null,
            "right" => 1.0,
            _ => null,
        };
    }
}
