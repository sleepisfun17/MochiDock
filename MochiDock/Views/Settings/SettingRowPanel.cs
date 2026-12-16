using System.Windows;
using System.Windows.Controls;
using Size = System.Windows.Size;
using Point = System.Windows.Point;

namespace MochiDock.Views.Settings;

/// <summary>
/// Lays out a settings row's text (first child) and control (second child). The control sits on the right while the text keeps at least
/// <see cref="MinTextWidth"/>; otherwise it moves below the text and gets the full width, so wrapping controls can wrap.
/// </summary>
public sealed class SettingRowPanel : System.Windows.Controls.Panel
{
    public const double MinTextWidth = 200;
    private const double Gap = 24, StackedGap = 8, MinControlWidth = 120;
    private bool _stacked;

    protected override Size MeasureOverride(Size available)
    {
        if (InternalChildren.Count < 2) return default;
        UIElement text = InternalChildren[0], control = InternalChildren[1];
        control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = available.Width;
        double controlWidth = Math.Max(control.DesiredSize.Width, MinControlWidth);
        _stacked = !double.IsInfinity(width) && controlWidth > width - MinTextWidth - Gap;
        if (_stacked)
        {
            text.Measure(new Size(width, double.PositiveInfinity));
            control.Measure(new Size(width, double.PositiveInfinity));
            return new Size(width, text.DesiredSize.Height + StackedGap + control.DesiredSize.Height);
        }
        text.Measure(new Size(double.IsInfinity(width) ? width : width - controlWidth - Gap, double.PositiveInfinity));
        double needed = double.IsInfinity(width) ? text.DesiredSize.Width + Gap + controlWidth : width;
        return new Size(needed, Math.Max(text.DesiredSize.Height, control.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (InternalChildren.Count < 2) return final;
        UIElement text = InternalChildren[0], control = InternalChildren[1];
        if (_stacked)
        {
            text.Arrange(new Rect(0, 0, final.Width, text.DesiredSize.Height));
            control.Arrange(new Rect(new Point(0, text.DesiredSize.Height + StackedGap), control.DesiredSize));
            return final;
        }
        double controlWidth = Math.Max(control.DesiredSize.Width, MinControlWidth);
        text.Arrange(new Rect(0, Math.Max(0, (final.Height - text.DesiredSize.Height) / 2), Math.Max(0, final.Width - controlWidth - Gap), text.DesiredSize.Height));
        control.Arrange(new Rect(Math.Max(0, final.Width - controlWidth), Math.Max(0, (final.Height - control.DesiredSize.Height) / 2), controlWidth, control.DesiredSize.Height));
        return final;
    }
}
