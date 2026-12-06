using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Control = System.Windows.Controls.Control;
using Panel = System.Windows.Controls.Panel;
using Path = System.Windows.Shapes.Path;
using Size = System.Windows.Size;

namespace MochiDock.Controls;

/// <summary>
/// The dock header's tab strip. Lays its tab buttons out left to right using a fixed reserve for the widest active tab label so
/// tabs never jump in or out of the "⋯" More menu when switching tabs. When an overflow tab is active, the More button itself
/// displays that tab's icon and label as the active pill. Tabs that do not fit are arranged off the strip (it clips) so they stay
/// in the tree: their bindings, the wheel cycling and the menu still work with them.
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
    private UIElement? _syncedOverflowTab;
    private bool _syncedOverflowActive;

    public OverflowTabPanel() => ClipToBounds = true;

    /// <summary>The tabs that do not fit, in strip order; the More menu lists these.</summary>
    public IReadOnlyList<UIElement> OverflowTabs => _overflow;

    /// <summary>The currently active tab if it resides in the More menu, or null when the active tab is in the strip.</summary>
    public UIElement? ActiveOverflowTab { get; private set; }

    /// <summary>The "⋯" More button element, if present.</summary>
    public UIElement? MoreButtonElement => MoreButton;

    /// <summary>The width all visible tabs need side by side (including the widest active label); the header uses it to decide whether the date fits too.</summary>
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
        var baseWidths = new double[tabs.Count];
        double maxStripLabelExtra = 0;
        double maxOverflowMoreExtra = 0;
        for (int i = 0; i < tabs.Count; i++)
        {
            (baseWidths[i], double stripExtra, double moreExtra) = MeasureTabMetrics(tabs[i]);
            maxStripLabelExtra = Math.Max(maxStripLabelExtra, stripExtra);
            maxOverflowMoreExtra = Math.Max(maxOverflowMoreExtra, moreExtra);
        }

        double moreBaseWidth = MeasureMoreBaseWidth(MoreButton);
        NaturalWidth = baseWidths.Sum() + maxStripLabelExtra;
        double activeReserve = Math.Max(maxStripLabelExtra, maxOverflowMoreExtra);
        var fit = MochiDock.Core.TabOverflowLayout.Fit(baseWidths, activeReserve, availableSize.Width, moreBaseWidth);

        var shown = fit.Shown.Select(i => tabs[i]).ToList();
        var overflow = fit.Overflow.Select(i => tabs[i]).ToList();

        int selected = tabs.FindIndex(t => t is FrameworkElement f && Equals(f.Tag, "Active"));
        UIElement? activeOverflow = selected >= 0 && fit.Overflow.Contains(selected) ? tabs[selected] : null;
        ActiveOverflowTab = activeOverflow;
        if (SyncMoreButton(MoreButton as Button, activeOverflow as Button) && MoreButton is { } moreBtn)
        {
            moreBtn.Measure(unbounded);
            height = Math.Max(height, moreBtn.DesiredSize.Height);
        }

        bool changed = !overflow.SequenceEqual(_overflow);
        _shown = shown;
        _overflow = overflow;
        if (changed) Dispatcher.BeginInvoke(() => OverflowChanged?.Invoke(this, EventArgs.Empty));

        double used = shown.Sum(t => t.DesiredSize.Width) + (fit.HasOverflow ? (MoreButton?.DesiredSize.Width ?? 0) : 0);
        double width = double.IsInfinity(availableSize.Width) ? used : Math.Min(used, availableSize.Width);
        return new Size(width, height);
    }

    private static (double baseWidth, double stripLabelExtra, double overflowMoreExtra) MeasureTabMetrics(UIElement tab)
    {
        var label = ((tab as ContentControl)?.Content as Panel)?.Children.OfType<TextBlock>().FirstOrDefault();
        double activePaddingExtra = tab is Control c && Equals(c.Tag, "Active")
            ? Math.Max(0, c.Padding.Left + c.Padding.Right - 14)
            : 0;
        double baseWidth = Math.Max(0, tab.DesiredSize.Width - (label?.DesiredSize.Width ?? 0) - activePaddingExtra);
        if (label == null || string.IsNullOrEmpty(label.Text))
            return (baseWidth, 0, 0);

        var formatted = new FormattedText(
            label.Text,
            CultureInfo.CurrentUICulture,
            label.FlowDirection,
            new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch),
            label.FontSize,
            Brushes.Black,
            VisualTreeHelper.GetDpi(label).PixelsPerDip);
        double textWidth = Math.Ceiling(formatted.WidthIncludingTrailingWhitespace);
        // Active strip tab adds 6px padding + 5,0,3,0 margin (14 DIPs); active More pill adds 6px padding + 14x14 icon + 5 margin + label + 5 margin (30 DIPs).
        return (baseWidth, textWidth + 14, textWidth + 30);
    }

    private static double MeasureMoreBaseWidth(UIElement? more)
    {
        if (more == null) return 0;
        var navMore = (more as ContentControl)?.Content is Panel panel
            ? panel.Children.OfType<ContentControl>().LastOrDefault()
            : null;
        double iconWidth = navMore?.DesiredSize.Width > 0 ? navMore.DesiredSize.Width : 14;
        double margin = more is FrameworkElement fe ? fe.Margin.Left + fe.Margin.Right : 2;
        // ActivityTabButton's inactive horizontal Padding is 7+7 = 14 DIPs.
        return iconWidth + 14 + margin;
    }

    private bool SyncMoreButton(Button? moreButton, Button? activeOverflow)
    {
        bool isActive = activeOverflow != null;
        if (_syncedOverflowActive == isActive && ReferenceEquals(_syncedOverflowTab, activeOverflow))
            return false;

        _syncedOverflowActive = isActive;
        _syncedOverflowTab = activeOverflow;
        if (moreButton == null) return false;

        var panel = moreButton.Content as Panel;
        var iconHost = panel?.Children.OfType<ContentControl>().FirstOrDefault(c => c.Name == "HeaderMoreActiveIcon");
        var labelTb = panel?.Children.OfType<TextBlock>().FirstOrDefault(t => t.Name == "HeaderMoreActiveLabel");

        if (activeOverflow != null)
        {
            string name = AutomationProperties.GetName(activeOverflow);
            var icon = (activeOverflow.Content as Panel)?.Children.OfType<ContentControl>().FirstOrDefault();
            moreButton.Tag = "Active";
            moreButton.ToolTip = string.IsNullOrEmpty(name) ? "More tabs" : $"{name} (More tabs)";
            if (labelTb != null)
            {
                labelTb.Text = name;
                labelTb.Visibility = string.IsNullOrEmpty(name) ? Visibility.Collapsed : Visibility.Visible;
            }
            if (iconHost != null)
            {
                var cloned = CloneTabIcon(icon);
                iconHost.Content = cloned;
                iconHost.Visibility = cloned != null ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        else
        {
            moreButton.Tag = null;
            moreButton.ToolTip = "More tabs";
            if (labelTb != null)
            {
                labelTb.Text = string.Empty;
                labelTb.Visibility = Visibility.Collapsed;
            }
            if (iconHost != null)
            {
                iconHost.Content = null;
                iconHost.Visibility = Visibility.Collapsed;
            }
        }

        return true;
    }

    private static Viewbox? CloneTabIcon(ContentControl? sourceIcon)
    {
        if (sourceIcon?.Content is not Viewbox srcBox || srcBox.Child is not Canvas srcCanvas)
            return null;

        var dstCanvas = new Canvas { Width = srcCanvas.Width, Height = srcCanvas.Height };
        foreach (var srcPath in srcCanvas.Children.OfType<Path>())
        {
            var dstPath = new Path
            {
                Data = srcPath.Data,
                StrokeThickness = srcPath.StrokeThickness,
                StrokeStartLineCap = srcPath.StrokeStartLineCap,
                StrokeEndLineCap = srcPath.StrokeEndLineCap,
                StrokeLineJoin = srcPath.StrokeLineJoin,
            };
            if (srcPath.Stroke != null)
                dstPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "IslandInkBrush");
            if (srcPath.Fill != null)
                dstPath.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "IslandInkBrush");
            dstCanvas.Children.Add(dstPath);
        }
        return new Viewbox { Width = srcBox.Width, Height = srcBox.Height, Child = dstCanvas };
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
