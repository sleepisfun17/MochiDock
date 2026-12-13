using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Panel = System.Windows.Controls.Panel;
using Size = System.Windows.Size;

namespace MochiDock.Views.Settings;

/// <summary>
/// The rows of one settings panel. The row that is visibly last loses its divider (rows are shown and hidden at run time, so this is
/// decided at layout), and content that is not a row gets the breathing room a row would have had.
/// </summary>
public class SettingsGroup : StackPanel
{
    private const double Gap = 12;

    /// <summary>False inside an expander, which has padding of its own.</summary>
    public bool Pad { get; set; } = true;

    protected override Size MeasureOverride(Size constraint)
    {
        var rows = new List<SettingRow>();
        var shown = new List<UIElement>();
        Collect(this, true, rows, shown);
        var last = shown.LastOrDefault() as SettingRow;
        foreach (var row in rows) row.IsLast = ReferenceEquals(row, last);

        var size = base.MeasureOverride(constraint);
        double extra = !Pad || shown.Count == 0 ? 0 : (shown[0] is SettingRow ? 0 : Gap) + (last != null ? 0 : Gap);
        return new Size(size.Width, size.Height + extra);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var shown = new List<UIElement>();
        Collect(this, true, new List<SettingRow>(), shown);
        double y = Pad && shown.Count > 0 && shown[0] is not SettingRow ? Gap : 0;
        foreach (UIElement child in InternalChildren)
        {
            double height = child.DesiredSize.Height;
            child.Arrange(new Rect(0, y, arrangeSize.Width, height));
            y += height;
        }
        return arrangeSize;
    }

    // Every row, and in order every element that takes up space; plain panels are looked into.
    private static void Collect(Panel panel, bool visible, List<SettingRow> rows, List<UIElement> shown)
    {
        foreach (UIElement child in panel.Children)
        {
            bool childVisible = visible && child.Visibility == Visibility.Visible;
            if (child is SettingRow row) rows.Add(row);
            if (child is StackPanel nested) Collect(nested, childVisible, rows, shown);
            else if (childVisible && child is not TextBlock { Text: "" } && child is not ItemsControl { HasItems: false }) shown.Add(child);
        }
    }
}
