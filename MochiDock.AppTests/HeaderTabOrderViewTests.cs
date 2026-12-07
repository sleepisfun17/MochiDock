using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views.Settings;
using MochiDock.Views.Settings.Sections;
using Button = System.Windows.Controls.Button;
using Size = System.Windows.Size;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class HeaderTabOrderViewTests(WpfFixture wpf)
{
    private static Button MakeTab(string label, bool active = false)
    {
        var panel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        panel.Children.Add(new ContentControl { Width = 14, Height = 14 });
        panel.Children.Add(new TextBlock { Text = label, Visibility = active ? Visibility.Visible : Visibility.Collapsed });
        var btn = new Button { Content = panel, Tag = active ? "Active" : null };
        AutomationProperties.SetName(btn, label);
        return btn;
    }

    private static Button MakeMoreButton()
    {
        var panel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        panel.Children.Add(new ContentControl { Name = "HeaderMoreActiveIcon", Width = 14, Height = 14, Visibility = Visibility.Collapsed });
        panel.Children.Add(new TextBlock { Name = "HeaderMoreActiveLabel", Visibility = Visibility.Collapsed });
        panel.Children.Add(new ContentControl { Width = 14, Height = 14 });
        var btn = new Button { Content = panel };
        OverflowTabPanel.SetIsMoreButton(btn, true);
        return btn;
    }

    [Fact]
    public void OverflowTabPanel_ReflectsReorderedChildrenInStripAndOverflow() => wpf.Run(() =>
    {
        AppResources.Load();
        var panel = new OverflowTabPanel();
        var media = MakeTab("Media");
        var stats = MakeTab("Stats");
        var fx = MakeTab("FX rates", active: true);
        var more = MakeMoreButton();

        // Put FX rates first (after Media) and Stats last, then constrain width so Stats overflows.
        panel.Children.Add(media);
        panel.Children.Add(fx);
        panel.Children.Add(stats);
        panel.Children.Add(more);

        panel.Measure(new Size(double.PositiveInfinity, 32));
        double constrained = Math.Max(1, panel.NaturalWidth - 2);
        panel.Measure(new Size(constrained, 32));
        panel.Arrange(new Rect(0, 0, constrained, 32));

        var tabNames = panel.Tabs.Select(AutomationProperties.GetName).ToArray();
        Assert.Equal(new[] { "Media", "FX rates", "Stats" }, tabNames);
        Assert.True(panel.IsShown(fx));
        Assert.Contains(stats, panel.OverflowTabs);
        Assert.Null(panel.ActiveOverflowTab);
    });

    [Fact]
    public void TabsSectionView_ConstructsAndNormalizesDefaultOrder() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
        var view = new TabsSectionView();
        Assert.NotNull(view.FindName("TabOrderList"));
        Assert.NotNull(view.FindName("ResetTabOrderBtn"));
    });

    [Theory]
    [InlineData(0, 0)]
    [InlineData(14, 0)]
    [InlineData(15, 1)]
    [InlineData(50, 1)]
    [InlineData(200, 3)]
    public void InsertionSlot_SplitsEachCardAtItsMiddle(double cursorY, int slot) =>
        Assert.Equal(slot, ReorderSlots.InsertionSlot(cursorY, [(0, 30), (35, 40), (80, 30)]));

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 1, null)]
    [InlineData(2, 1, null)]
    [InlineData(3, 1, 2)]
    public void TargetIndex_IgnoresTheSourceSlotsAndAccountsForRemoval(int slot, int source, int? target) =>
        Assert.Equal(target, ReorderSlots.TargetIndex(slot, source));
}
