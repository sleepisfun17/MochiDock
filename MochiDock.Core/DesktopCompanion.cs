namespace MochiDock.Core;

/// <summary>Size presets for the floating Desktop Companion mascot.</summary>
public enum CompanionSize { Small, Medium, Large }

/// <summary>Physical-pixel rectangle used for monitor bounds and companion positioning.</summary>
public readonly record struct CompanionRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
}

/// <summary>
/// Pure layout, clamping, drag-vs-click, visibility, and speech rules for Desktop Companion mode.
/// </summary>
public static class DesktopCompanion
{
    public static CompanionSize ParseSize(string? value) =>
        (value ?? "").Trim().ToLowerInvariant() switch
        {
            "small" => CompanionSize.Small,
            "large" => CompanionSize.Large,
            _ => CompanionSize.Medium,
        };

    public static string NormalizeSize(string? value) => ParseSize(value) switch
    {
        CompanionSize.Small => "Small",
        CompanionSize.Large => "Large",
        _ => "Medium",
    };

    /// <summary>DIP dimensions for <see cref="MascotControl"/> preserving its 30:26 aspect ratio.</summary>
    public static (double Width, double Height) MascotDimensions(CompanionSize size) => size switch
    {
        CompanionSize.Small => (56, 49),
        CompanionSize.Large => (96, 83),
        _ => (76, 66),
    };

    /// <summary>
    /// Transparent DIP margin around <c>MascotControl</c> so cat ears, tail, glow, squish, and bounce never clip at the window edge.
    /// </summary>
    public static (double Left, double Top, double Right, double Bottom) OverflowPadding(CompanionSize size) => size switch
    {
        CompanionSize.Small => (22, 26, 22, 16),
        CompanionSize.Large => (38, 42, 38, 24),
        _ => (30, 34, 30, 20),
    };

    /// <summary>Default placement at the bottom-right corner of the primary monitor's work area.</summary>
    public static (int X, int Y) DefaultPosition(CompanionRect primaryWorkArea, int winW, int winH, int marginPx = 28)
    {
        int x = Math.Max(primaryWorkArea.Left, primaryWorkArea.Right - winW - marginPx);
        int y = Math.Max(primaryWorkArea.Top, primaryWorkArea.Bottom - winH - marginPx);
        return (x, y);
    }

    /// <summary>
    /// Clamps (<paramref name="x"/>, <paramref name="y"/>) inside the nearest available monitor work area,
    /// falling back to <paramref name="primaryWorkArea"/> if no monitor list is provided.
    /// </summary>
    public static (int X, int Y) ClampToMonitors(
        int x, int y, int winW, int winH,
        IReadOnlyList<CompanionRect> workAreas,
        CompanionRect primaryWorkArea,
        int marginPx = 8)
    {
        var mon = PickMonitor(x, y, winW, winH, workAreas, primaryWorkArea);
        int minX = mon.Left + marginPx;
        int maxX = mon.Right - winW - marginPx;
        int clampedX = maxX >= minX ? Math.Clamp(x, minX, maxX) : mon.Left;

        int minY = mon.Top + marginPx;
        int maxY = mon.Bottom - winH - marginPx;
        int clampedY = maxY >= minY ? Math.Clamp(y, minY, maxY) : mon.Top;

        return (clampedX, clampedY);
    }

    private static CompanionRect PickMonitor(
        int x, int y, int winW, int winH,
        IReadOnlyList<CompanionRect> workAreas,
        CompanionRect primaryWorkArea)
    {
        if (workAreas.Count == 0) return primaryWorkArea;

        int cx = x + winW / 2;
        int cy = y + winH / 2;

        foreach (var area in workAreas)
        {
            if (cx >= area.Left && cx < area.Right && cy >= area.Top && cy < area.Bottom)
                return area;
        }

        CompanionRect best = workAreas[0];
        long bestDistSq = long.MaxValue;
        foreach (var area in workAreas)
        {
            long nearX = Math.Clamp(cx, area.Left, area.Right);
            long nearY = Math.Clamp(cy, area.Top, area.Bottom);
            long dx = cx - nearX;
            long dy = cy - nearY;
            long distSq = dx * dx + dy * dy;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = area;
            }
        }
        return best;
    }

    public static bool IsDragGesture(int startX, int startY, int curX, int curY, int thresholdPx = 5)
    {
        long dx = curX - startX;
        long dy = curY - startY;
        return dx * dx + dy * dy >= (long)thresholdPx * thresholdPx;
    }

    /// <summary>Damped opposite tilt angle (degrees) while dragging the desktop companion horizontally.</summary>
    public static double DragTiltAngle(double deltaX, double maxAngle = 12.0)
    {
        if (!double.IsFinite(deltaX) || !double.IsFinite(maxAngle) || maxAngle <= 0) return 0;
        return Math.Clamp(-deltaX * 0.45, -maxAngle, maxAngle);
    }

    public static bool ShouldShow(bool enabled, bool isGaming, bool isFullscreenOnMonitor, bool isLocked, bool displayAwake) =>
        enabled && !isGaming && !isFullscreenOnMonitor && !isLocked && displayAwake;

    /// <summary>True when placing the speech bubble above the mascot would clip past the top of the monitor work area.</summary>
    public static bool ShouldPlaceBubbleBelow(int mascotTopPx, int bubbleHeightPx, int monitorWorkTopPx, int marginPx = 12) =>
        mascotTopPx - bubbleHeightPx - marginPx < monitorWorkTopPx;

    /// <summary>
    /// Horizontal layout of the speech bubble: its left edge centred on the mascot but kept <paramref name="edgeMargin"/> inside
    /// the monitor work area, and the tail's x inside the bubble pointing at the mascot, clamped to the straight part of the edge
    /// (past the corner radius plus half the tail width). All values share one unit (pixels or DIPs).
    /// </summary>
    public static (double Left, double TailX) BubbleLayout(
        double mascotCenterX, double bubbleWidth, double workLeft, double workRight,
        double edgeMargin, double cornerRadius, double tailHalfWidth)
    {
        double minLeft = workLeft + edgeMargin;
        double maxLeft = workRight - edgeMargin - bubbleWidth;
        double left = mascotCenterX - bubbleWidth / 2;
        left = maxLeft < minLeft ? minLeft : Math.Clamp(left, minLeft, maxLeft);

        double minTail = cornerRadius + tailHalfWidth;
        double maxTail = bubbleWidth - cornerRadius - tailHalfWidth;
        double tailX = maxTail < minTail ? bubbleWidth / 2 : Math.Clamp(mascotCenterX - left, minTail, maxTail);
        return (left, tailX);
    }
}

/// <summary>Short reactive speech lines for the Desktop Companion bubble.</summary>
public static class CompanionSpeech
{
    private static readonly string[] MochiLines =
    {
        "Hehe~",
        "*squish*",
        "Happy to help!",
        "Boing~",
        "Need anything?",
    };

    private static readonly string[] CatLines =
    {
        "Purr~",
        "Nya~",
        "Happy to help!",
        "*purrs softly*",
        "Mrrp~",
    };

    private static readonly string[] DizzyLines =
    {
        "Whoa, spinning~!",
        "Too fast~!",
        "Dizzy... @_@",
    };

    public static string PettingLine(MascotKind kind, bool dizzy, int index)
    {
        string[] pool = dizzy
            ? DizzyLines
            : kind is MascotKind.Kuro or MascotKind.Shiro
                ? CatLines
                : MochiLines;

        int safe = index % pool.Length;
        if (safe < 0) safe += pool.Length;
        return pool[safe];
    }

    public static string Truncate(string? text, int maxChars = 96)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string clean = text.Replace("\r\n", " · ").Replace("\n", " · ").Replace("\r", " · ").Trim();
        if (maxChars <= 1) return clean.Length > 0 ? "…" : "";
        return clean.Length <= maxChars ? clean : clean[..(maxChars - 1)].TrimEnd() + "…";
    }
}
