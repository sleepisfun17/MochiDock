using System;

namespace MochiDock.Core;

/// <summary>
/// Where the logos of the running AI agents sit inside the capsule. They go to the lighter side: beside Mochi when the right side has a
/// badge (weather, prayer) or the words "needs you" (<see cref="BesideMochi"/>), else at the right rim, across from Mochi (<see cref="AtRim"/>).
/// </summary>
/// <param name="Extra">What the capsule gains in width.</param>
/// <param name="RightMargin">From the logos to the capsule's inner right rim.</param>
public readonly record struct CapsuleAgentsSlot(double Extra, double RightMargin)
{
    /// <summary>The space at the rim, as in <see cref="CapsuleClockLayout"/>, and the space from Mochi to the logos.</summary>
    public const double Edge = CapsuleClockLayout.DefaultSpace, Gap = 8;

    /// <summary>The resting capsule <c>[Mochi logos] clock [right]</c>. Without Mochi the logos are the left item, and the three are evenly spaced.</summary>
    public static CapsuleClockLayoutResult BesideMochi(double clockWidth, double mochiWidth, double logosWidth, double rightWidth, CapsuleClockAlignment alignment, double border) =>
        mochiWidth > 0
            ? CapsuleClockLayout.Compute(clockWidth, mochiWidth + Gap + logosWidth, rightWidth, alignment, border: border)
            : CapsuleClockLayout.Compute(clockWidth, logosWidth, rightWidth, CapsuleClockAlignment.EvenSpacing, border: border);

    /// <summary>The width of the item at the right of a layout.</summary>
    public static double RightWidth(CapsuleClockLayoutResult layout) => layout.RightColumn - layout.Edge - layout.RightGap + CapsuleClockLayout.ClockSafety / 2;

    /// <summary>At the right rim, after everything else. <paramref name="free"/>: the empty space that is already there; when it is enough, the capsule keeps its width.</summary>
    public static CapsuleAgentsSlot AtRim(double contentWidth, double free)
    {
        double extra = Math.Max(0, contentWidth + Edge * 2 - free);
        return new(extra, extra > 0 ? Edge : (free - contentWidth) / 2);
    }

    /// <summary>
    /// How much of <paramref name="extra"/> is there while the capsule still grows or shrinks, so the clock never loses width to the logos.
    /// </summary>
    public static double Reserve(double extra, double capsuleWidth, double widthWithout)
    {
        double over = capsuleWidth - widthWithout;
        return over >= extra - 1 ? extra : Math.Max(0, over);   // within a pixel of rounding it is all there
    }
}
