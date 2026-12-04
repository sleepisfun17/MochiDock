using System.Windows;
using System.Windows.Media;

namespace MochiDock.Controls;

/// <summary>
/// One closed outline for the Desktop Companion speech bubble: a rounded body with a soft tail whose sides curve into the tip,
/// so fill, stroke and shadow have no seam between body and tail.
/// </summary>
public static class SpeechBubbleGeometry
{
    public const double TailWidth = 14;
    public const double TailHeight = 8;
    public const double DefaultRadius = 12;

    /// <summary>
    /// Builds the outline for a body of <paramref name="width"/> x <paramref name="height"/>. With the tail on the bottom the body
    /// spans y 0..height and the tip is at height + <see cref="TailHeight"/>; with the tail on top the tip is at y 0 and the body
    /// spans TailHeight..TailHeight + height. <paramref name="tailX"/> is the tip's x, clamped to the straight part of the edge.
    /// </summary>
    public static Geometry Build(double width, double height, double radius, double tailX, bool tailOnTop)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);
        double r = Math.Max(0, Math.Min(radius, Math.Min(width, height) / 2));
        double half = TailWidth / 2;
        double minTail = r + half, maxTail = width - r - half;
        tailX = maxTail < minTail ? width / 2 : Math.Clamp(tailX, minTail, maxTail);

        // Drawn with the tail on the bottom, then mirrored vertically for a tail on top.
        double total = height + TailHeight;
        Point P(double x, double y) => new(x, tailOnTop ? total - y : y);
        var sweep = tailOnTop ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
        var corner = new Size(r, r);

        var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(P(r, 0), isFilled: true, isClosed: true);
            ctx.LineTo(P(width - r, 0), true, true);
            ctx.ArcTo(P(width, r), corner, 0, false, sweep, true, true);
            ctx.LineTo(P(width, height - r), true, true);
            ctx.ArcTo(P(width - r, height), corner, 0, false, sweep, true, true);

            // Tail: each side curves from the body edge into a small rounded tip at height + TailHeight.
            ctx.LineTo(P(tailX + half, height), true, true);
            ctx.QuadraticBezierTo(P(tailX + 2.5, height + 1.5), P(tailX + 0.8, height + 7), true, true);
            ctx.QuadraticBezierTo(P(tailX, height + 9), P(tailX - 0.8, height + 7), true, true);
            ctx.QuadraticBezierTo(P(tailX - 2.5, height + 1.5), P(tailX - half, height), true, true);

            ctx.LineTo(P(r, height), true, true);
            ctx.ArcTo(P(0, height - r), corner, 0, false, sweep, true, true);
            ctx.LineTo(P(0, r), true, true);
            ctx.ArcTo(P(r, 0), corner, 0, false, sweep, true, true);
        }
        geometry.Freeze();
        return geometry;
    }
}
