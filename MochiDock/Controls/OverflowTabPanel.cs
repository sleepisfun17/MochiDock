using System.Windows;
using System.Windows.Controls;
using Panel = System.Windows.Controls.Panel;
using Size = System.Windows.Size;

namespace MochiDock.Controls;

/// <summary>
/// The dock header's tab strip. Lays its tab buttons out left to right; when they do not all fit, the ones that do not go into the
/// "⋯" More button's menu instead of being cut off at the edge (MochiDock.Core.TabOverflowLayout decides which). The selected tab
/// (Tag "Active") is always shown. The More button is a child marked with <see cref="IsMoreButtonProperty"/>; it is placed after the
/// shown tabs only while something overflows. Tabs that do not fit are arranged off the strip (it clips) so they stay in the tree:
/// their bindings, the wheel cycling and the menu still work with them.
/// </summary>
public sealed class OverflowTabPanel : Panel
{
    public static readonly DependencyProperty IsMoreButtonProperty = DependencyProperty.RegisterAttached(
        "IsMoreButton", typeof(bool), typeof(OverflowTabPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));
    public static bool GetIsMoreButton(DependencyObject d) => (bool)d.GetValue(IsMoreButtonProperty);
    public static void SetIsMoreButton(DependencyObject d, bool value) => d.SetValue(IsMoreButtonProperty, value);

    private const double Offstage = -100000;
    private List<UIElement> _shown = new();
    private List<UIElement> _overflow = new();

    public OverflowTabPanel() => ClipToBounds = true;

    /// <summary>The tabs that do not fit, in strip order; the More menu lists these.</summary>
    public IReadOnlyList<UIElement> OverflowTabs => _overflow;

    /// <summary>The width all visible tabs need side by side (the selected one with its label); the header uses it to decide whether the date fits too.</summary>
    public double NaturalWidth { get; private set; }

    /// <summary>Raised after a layout pass in which the set of tabs in the More menu changed.</summary>
    public event EventHandler? OverflowChanged;

    /// <summary>The visible tab buttons in strip order (the More button excluded).</summary>
    public IEnumerable<UIElement> Tabs => InternalChildren.Cast<UIElement>().Where(c => !GetIsMoreButton(c) && c.Visibility != Visibility.Collapsed);

    private UIElement? MoreButton => InternalChildren.Cast<UIElement>().FirstOrDefault(GetIsMoreButton);

    protected override Size MeasureOverride(Size availableSize)
    {
        var unbounded = new Size(double.PositiveInfinity, availableSize.Height);
        double height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(unbounded);
            height = Math.Max(height, child.DesiredSize.Height);
        }

        var tabs = Tabs.ToList();
        var widths = tabs.Select(t => t.DesiredSize.Width).ToArray();
        NaturalWidth = widths.Sum();
        int selected = tabs.FindIndex(t => t is FrameworkElement f && Equals(f.Tag, "Active"));
        double moreWidth = MoreButton?.DesiredSize.Width ?? 0;
        var fit = MochiDock.Core.TabOverflowLayout.Fit(widths, availableSize.Width, moreWidth, selected);

        var shown = fit.Shown.Select(i => tabs[i]).ToList();
        var overflow = fit.Overflow.Select(i => tabs[i]).ToList();
        bool changed = !overflow.SequenceEqual(_overflow);
        _shown = shown;
        _overflow = overflow;
        if (changed) Dispatcher.BeginInvoke(() => OverflowChanged?.Invoke(this, EventArgs.Empty));

        double used = shown.Sum(t => t.DesiredSize.Width) + (fit.HasOverflow ? moreWidth : 0);
        double width = double.IsInfinity(availableSize.Width) ? used : Math.Min(used, availableSize.Width);
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        var shown = new HashSet<UIElement>(_shown);
        foreach (UIElement child in InternalChildren)
        {
            if (GetIsMoreButton(child) || child.Visibility == Visibility.Collapsed) continue;
            if (shown.Contains(child))
            {
                child.Arrange(new Rect(x, (finalSize.Height - child.DesiredSize.Height) / 2, child.DesiredSize.Width, child.DesiredSize.Height));
                x += child.DesiredSize.Width;
            }
            else
            {
                child.Arrange(new Rect(Offstage, 0, child.DesiredSize.Width, child.DesiredSize.Height));
            }
        }
        if (MoreButton is { } more)
        {
            if (_overflow.Count > 0)
                more.Arrange(new Rect(x, (finalSize.Height - more.DesiredSize.Height) / 2, more.DesiredSize.Width, more.DesiredSize.Height));
            else
                more.Arrange(new Rect(Offstage, 0, more.DesiredSize.Width, more.DesiredSize.Height));
        }
        return finalSize;
    }

    /// <summary>True when the element is drawn in the strip (not in the More menu and not off the strip).</summary>
    public bool IsShown(UIElement element) => _shown.Contains(element) || (GetIsMoreButton(element) && _overflow.Count > 0);
}
