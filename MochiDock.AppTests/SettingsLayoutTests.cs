using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MochiDock.Views.Cards;
using MochiDock.Views.Settings;
using Xunit;
using Size = System.Windows.Size;
using Point = System.Windows.Point;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class SettingsLayoutTests(WpfFixture wpf)
{
    // Width of a section at the Settings window's minimum size (760 less the sidebar, scroller padding and scroll bar).
    private const double NarrowestSection = 460;

    [Theory]
    [InlineData(NarrowestSection)]
    [InlineData(600)]
    public void NoSettingsRowSqueezesItsTextOrCutsOffItsControl(double width) => wpf.Run(() =>
    {
        Load();
        var problems = new List<string>();
        int rows = 0;
        foreach (var type in typeof(SettingRow).Assembly.GetTypes().Where(t => t.Namespace == "MochiDock.Views.Settings.Sections" && typeof(FrameworkElement).IsAssignableFrom(t) && !t.IsAbstract))
        {
            var view = (FrameworkElement)Activator.CreateInstance(type)!;
            Layout(view, width);
            foreach (var panel in Descendants(view).OfType<SettingRowPanel>().Where(p => p.IsVisible || p.ActualWidth > 0))
            {
                rows++;
                var row = (SettingRow)panel.TemplatedParent;
                var text = (FrameworkElement)panel.Children[0];
                if (text.ActualWidth < Math.Min(SettingRowPanel.MinTextWidth, panel.ActualWidth) - 0.5)
                    problems.Add($"{type.Name} '{row.Label}': text is {text.ActualWidth:0} wide");
                foreach (var element in Descendants(panel.Children[1]).OfType<FrameworkElement>().Where(e => e is System.Windows.Controls.Control or TextBlock && e.ActualWidth > 0))
                {
                    double right = element.TranslatePoint(new Point(element.ActualWidth, 0), panel).X;
                    if (right > panel.ActualWidth + 0.5) { problems.Add($"{type.Name} '{row.Label}': {element.GetType().Name} ends {right - panel.ActualWidth:0} past the row"); break; }
                }
            }
        }
        Assert.True(rows > 50, $"only {rows} rows were laid out");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    });

    [Fact]
    public void ACheckboxAtTheEndOfARowReachesTheEdgeAndIsInTheMiddle() => wpf.Run(() =>
    {
        Load();
        var problems = new List<string>();
        int rows = 0;
        foreach (var type in typeof(SettingRow).Assembly.GetTypes().Where(t => t.Namespace == "MochiDock.Views.Settings.Sections" && typeof(FrameworkElement).IsAssignableFrom(t) && !t.IsAbstract))
        {
            var view = (FrameworkElement)Activator.CreateInstance(type)!;
            Layout(view, 1200);
            foreach (var expander in Descendants(view).OfType<Expander>().ToList()) expander.IsExpanded = true;
            Layout(view, 1200);
            foreach (var panel in Descendants(view).OfType<SettingRowPanel>().Where(p => p.ActualWidth > 0))
            {
                var row = (SettingRow)panel.TemplatedParent;
                var last = row.Content as System.Windows.Controls.CheckBox ?? (row.Content as Panel)?.Children.OfType<FrameworkElement>().LastOrDefault(e => e.ActualWidth > 0) as System.Windows.Controls.CheckBox;
                if (last is not { ActualWidth: > 0 }) continue;
                rows++;
                double right = panel.ActualWidth - last.TranslatePoint(new Point(last.ActualWidth, 0), panel).X;
                if (Math.Abs(right) > 0.6) problems.Add($"{type.Name} '{row.Label}': {right:0.#} short of the edge");
                double off = last.TranslatePoint(new Point(0, last.ActualHeight / 2), panel).Y - panel.ActualHeight / 2;
                if (ReferenceEquals(last, row.Content) && Math.Abs(off) > 0.6) problems.Add($"{type.Name} '{row.Label}': {off:0.#} off the middle");
            }
        }
        Assert.True(rows > 50, $"only {rows} rows were checked");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    });

    [Fact]
    public void ACheckboxBesideAnotherControlIsLevelWithIt() => wpf.Run(() =>
    {
        Load();
        var problems = new List<string>();
        int rows = 0;
        foreach (var type in typeof(SettingRow).Assembly.GetTypes().Where(t => t.Namespace == "MochiDock.Views.Settings.Sections" && typeof(FrameworkElement).IsAssignableFrom(t) && !t.IsAbstract))
        {
            var view = (FrameworkElement)Activator.CreateInstance(type)!;
            Layout(view, 1200);
            foreach (var expander in Descendants(view).OfType<Expander>().ToList()) expander.IsExpanded = true;
            Layout(view, 1200);
            foreach (var row in Descendants(view).OfType<SettingRow>().Where(r => r.Content is StackPanel { Orientation: System.Windows.Controls.Orientation.Horizontal }))
            {
                var controls = ((StackPanel)row.Content).Children.OfType<System.Windows.Controls.Control>().Where(c => c.ActualHeight > 0).ToList();
                if (controls.Count < 2 || controls[0] is not System.Windows.Controls.CheckBox check) continue;
                rows++;
                double Middle(FrameworkElement e) => e.TranslatePoint(new Point(0, e.ActualHeight / 2), row).Y;
                double off = Middle(check) - Middle(controls[1]);
                if (Math.Abs(off) > 1) problems.Add($"{type.Name} '{row.Label}': the checkbox is {off:0.#} off");
                double gap = controls[1].TranslatePoint(default, row).X - check.TranslatePoint(new Point(check.ActualWidth, 0), row).X;
                if (gap is < 8 or > 14) problems.Add($"{type.Name} '{row.Label}': the gap is {gap:0.#}");
            }
        }
        Assert.True(rows >= 8, $"only {rows} rows were checked");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    });

    [Theory]
    [InlineData("Notifications", "ShowTimeRows", "Quiet hours end", "Quiet hours")]
    [InlineData("Notifications", "ShowTimeRows", "Habit reminder time", "Habit reminder")]
    [InlineData("Mascot", "ShowCompanionRows", "Speech bubbles", "Desktop companion")]
    public void ARowThatWaitsForItsSwitchIsHiddenAndASearchForItShowsTheSwitch(string section, string method, string hidden, string shown) => wpf.Run(() =>
    {
        Load();
        var type = typeof(SettingRow).Assembly.GetType($"MochiDock.Views.Settings.Sections.{section}SectionView")!;
        var view = (FrameworkElement)Activator.CreateInstance(type)!;
        var update = type.GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        update.Invoke(view, update.GetParameters().Length == 0 ? null : [false]);
        Layout(view, 800);
        SettingRow Row(string label) => Rows(view).Single(r => r.Label == label);
        Assert.False(Row(hidden).IsVisible || Row(hidden).ActualHeight > 0);
        Assert.Equal(shown, AdvancedSettingsWindow.ShownRow(view, Row(hidden)).Label);
        Assert.Equal(shown, AdvancedSettingsWindow.ShownRow(view, Row(shown)).Label);
    });

    [Fact]
    public void ALinkToARowFindsIt() => wpf.Run(() =>
    {
        Load();
        Assert.Contains(Rows(new MochiDock.Views.Settings.Sections.TabsSectionView()), r => r.Label == MochiDock.Core.SettingsSections.RowOf("focus-timer"));
        Assert.Contains(Rows(new MochiDock.Views.Settings.Sections.TaskbarSectionView()), r => r.Label == MochiDock.Core.SettingsSections.RowOf("taskbar-prayer"));
        Assert.Equal(MochiDock.Core.SettingsSections.Tabs, MochiDock.Core.SettingsSections.Resolve("focus-timer"));
        Assert.Equal(MochiDock.Core.SettingsSections.Taskbar, MochiDock.Core.SettingsSections.Resolve("taskbar-prayer"));
    });

    [Theory]
    [InlineData(MochiDock.Core.ThemePolicy.Default)]
    [InlineData(MochiDock.Core.ThemePolicy.Matcha)]
    public void PagesWithFoldedOptionsDraw(string theme) => wpf.Run(() =>
    {
        Load();
        MochiDock.Services.ThemeService.ApplyTheme(new Window(), theme);
        foreach (string section in new[] { "Notifications", "Location", "Calendar", "Hardware", "Privacy", "Gaming", "Data", "Email", "Capsule", "Mascot", "Tabs", "Taskbar" })
        {
            var view = (FrameworkElement)Activator.CreateInstance(typeof(SettingRow).Assembly.GetType($"MochiDock.Views.Settings.Sections.{section}SectionView")!)!;
            var frame = new Border { Child = view, Padding = new Thickness(14) };
            frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
            Layout(frame, 760);
            CardPicture.Save(frame, 760, frame.ActualHeight, $"settings-{section}-{theme}");
            var folds = Descendants(view).OfType<Expander>().ToList();
            Assert.True(section == "Tabs" || folds.Count > 0, section);
            Assert.All(folds, f => Assert.False(f.IsExpanded));
            foreach (var fold in folds) fold.IsExpanded = true;
            Layout(frame, 760);
            CardPicture.Save(frame, 760, frame.ActualHeight, $"settings-{section}-{theme}-open");
        }
    });

    private static IEnumerable<SettingRow> Rows(DependencyObject node) => LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()
        .SelectMany(c => c is SettingRow row ? [row] : Rows(c));

    [Fact]
    public void QuickSettingsRowsShareOneLeftEdgeAndFitTheirControls() => wpf.Run(() =>
    {
        Load();
        var view = new SettingsCardView();
        Layout(view, 620);
        var labels = Descendants(view).OfType<TextBlock>().Where(t => t.Style == view.FindResource("QuickRowLabel")).ToList();
        Assert.Equal(11, labels.Count);
        var grids = labels.Select(l => (Grid)l.Parent).Distinct().ToList();
        var lefts = new List<double>();
        foreach (var label in labels)
        {
            var grid = (Grid)label.Parent;
            int index = Grid.GetRow(label);
            var control = grid.Children.Cast<FrameworkElement>().Single(c => Grid.GetRow(c) == index && Grid.GetColumn(c) == 1);
            lefts.Add(control.TranslatePoint(default, view).X);
        }
        Assert.All(lefts, x => Assert.Equal(lefts[0], x, 0.5));
        // 26 for a row of checkboxes or radios, 32 for one with a dropdown or buttons, so the space between controls stays even.
        Assert.All(grids.SelectMany(g => g.RowDefinitions), r => Assert.Contains(Math.Round(r.ActualHeight), new[] { 26d, 32d }));
    });

    private static void Load()
    {
        AppResources.Load();
        Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MochiDock;component/Views/Settings/SettingsResources.xaml", UriKind.Relative) });
    }

    private static void Layout(FrameworkElement view, double width)
    {
        view.Measure(new Size(width, double.PositiveInfinity));
        view.Arrange(new Rect(0, 0, width, view.DesiredSize.Height));
        view.UpdateLayout();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }
}
