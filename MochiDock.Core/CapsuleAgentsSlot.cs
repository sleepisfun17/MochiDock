using System;

namespace MochiDock.Core;

/// <summary>
/// Where the logos of the running AI agents sit inside the capsule. They go to the lighter side: beside Mochi when the right side has a
/// badge (weather, prayer), the words "needs you" (<see cref="BesideMochi"/>) or the focus timer's tomato (<see cref="BesideFocusTimer"/>),
/// in the place of the music bars while a song plays (<see cref="InBarsPlace"/>), else at the right rim, across from Mochi (<see cref="AtRim"/>).
/// </summary>
/// <param name="Extra">What the capsule gains in width.</param>
/// <param name="RightMargin">From the logos to the capsule's inner right rim.</param>
public readonly record struct CapsuleAgentsSlot(double Extra, double RightMargin)
{
    /// <summary>The space at the rim, as in <see cref="CapsuleClockLayout"/>, and the space from Mochi to the logos.</summary>
    public const double Edge = CapsuleClockLayout.DefaultSpace, Gap = 8;
    /// <summary>The column of Mochi, and the one of the music bars or the tomato across from it (PillCol0 and PillCol2 in MainWindow.xaml).</summary>
    public const double SideColumn = 48;

    /// <summary>The resting capsule <c>[Mochi logos] clock [right]</c>. Without Mochi the logos are the left item, and the three are evenly spaced.</summary>
    public static CapsuleClockLayoutResult BesideMochi(double clockWidth, double mochiWidth, double logosWidth, double rightWidth, CapsuleClockAlignment alignment, double border) =>
        mochiWidth > 0
            ? CapsuleClockLayout.Compute(clockWidth, mochiWidth + Gap + logosWidth, rightWidth, alignment, border: border)
            : CapsuleClockLayout.Compute(clockWidth, logosWidth, rightWidth, CapsuleClockAlignment.EvenSpacing, border: border);

    /// <summary>The width of the item at the right of a layout.</summary>
    public static double RightWidth(CapsuleClockLayoutResult layout) => layout.RightColumn - layout.Edge - layout.RightGap + CapsuleClockLayout.ClockSafety / 2;

    /// <summary>While a song plays: the logos instead of the music bars, with both sides equally wide so the lyric stays centered. One or two logos fit where the bars were.</summary>
    public static CapsuleAgentsSides InBarsPlace(double logosWidth)
    {
        double side = Math.Max(SideColumn, Edge + logosWidth + Gap);
        return new(side, side, (side - SideColumn) * 2);
    }

    /// <summary>
    /// The focus timer <c>[Mochi logos] timer [tomato]</c>, with the timer centered. Without Mochi the wide column of the weather
    /// (<paramref name="rightColumn"/>) is not mirrored, as in the capsule without agents.
    /// </summary>
    /// <param name="chrome">The margins and border around <paramref name="textWidth"/>.</param>
    /// <param name="capsuleWidth">The capsule without agents; it only grows when the timer would not fit.</param>
    public static CapsuleAgentsSides BesideFocusTimer(double mochiWidth, double logosWidth, double rightColumn, double textWidth, double chrome, double capsuleWidth)
    {
        double items = mochiWidth > 0 ? mochiWidth + Gap + logosWidth : logosWidth;
        double left = Math.Max(Edge + items + Gap, mochiWidth > 0 ? rightColumn : Math.Min(rightColumn, SideColumn));
        double right = Math.Max(rightColumn, left);
        return new(left, right, Math.Max(0, CapsuleWidths.ForCenteredText(left, right, textWidth, chrome) - capsuleWidth));
    }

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

/// <summary>The side columns of a capsule with the logos in one of them, around a centered text.</summary>
/// <param name="Extra">What the capsule gains in width.</param>
public readonly record struct CapsuleAgentsSides(double Left, double Right, double Extra);
