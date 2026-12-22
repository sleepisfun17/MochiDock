using System;

namespace MochiDock.Core;

/// <summary>
/// Widths for capsule states whose middle text sits between two fixed side columns (Mochi on the left; badges such as the focus
/// timer's tomato and the weather on the right). The capsule must be at least both columns plus the text plus its chrome, or the
/// middle column collapses to nothing: a fixed 195 for focus plus weather hid the timer behind two 102-wide columns.
/// </summary>
public static class CapsuleWidths
{
    /// <summary>The capsule width that fits <paramref name="textWidth"/> between columns of <paramref name="left"/> and <paramref name="right"/>, plus margins and border (<paramref name="chrome"/>), capped at <paramref name="max"/>.</summary>
    // The meeting countdown: Mochi's 48 column (or 14 rim padding when hidden), the text's margin and border, and room on the right so it does not touch the rim.
    private const double MeetingSides = 48, MeetingNoMascotSide = 14, MeetingChrome = 46;
    public const double MeetingMinWidth = 195, MeetingNoMascotMinWidth = 160, MeetingMaxWidth = 380;

    /// <summary>The capsule width for "Title · in N min". Longer text than <see cref="MeetingMaxWidth"/> allows scrolls.</summary>
    public static double ForMeeting(double textWidth, bool showMascot = true) =>
        Math.Max(showMascot ? MeetingMinWidth : MeetingNoMascotMinWidth,
            ForCenteredText(showMascot ? MeetingSides : MeetingNoMascotSide, 0, textWidth, MeetingChrome, MeetingMaxWidth));

    /// <summary>The resting capsule with only Mochi and the clock: Mochi's 48 column, the same on the right to keep the clock in the middle, and all of the clock.</summary>
    public static double ForClock(double textWidth, double chrome) => Math.Max(125, ForCenteredText(48, 48, textWidth, chrome));

    public static double ForCenteredText(double left, double right, double textWidth, double chrome, double max = double.PositiveInfinity)
    {
        double width = Math.Ceiling(Math.Max(0, left) + Math.Max(0, right) + Math.Max(0, textWidth) + Math.Max(0, chrome));
        return Math.Min(width, max);
    }
}
