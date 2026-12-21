using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views.Cards;
using Xunit;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class ScheduleCardViewsTests(WpfFixture wpf)
{
    // The hover cards use only theme resources; a missing key or a card wider than its limit fails here in both themes.
    [Fact]
    public void CardsBuildInBothThemesAndStayWithinTheirWidth() => wpf.Run(() =>
    {
        AppResources.Load();
        var now = new DateTime(2026, 12, 22, 10, 0, 0);
        var ev = new AgendaEvent("u", new string('W', 120), now, now.AddHours(1), false, "Room 3", "https://meet.example/x", "Work");
        foreach (string theme in new[] { ThemePolicy.Matcha, ThemePolicy.Default })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var card = ScheduleCardViews.Build(ScheduleCards.ForEvent(ev, now, true, "Right-click to change"));
            var day = ScheduleCardViews.BuildDay(ScheduleCards.ForDay(now.Date, new[] { ev },
                new[] { new ScheduleCardTask("Selco server check", null, false, false) }, now, new[] { "Holiday" }, maxItems: 1));
            foreach (var element in new[] { card, day })
            {
                element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.InRange(element.DesiredSize.Width, 1, 290.5);
                Assert.True(element.DesiredSize.Height > 20);
            }
            Assert.Contains(FindText(day), t => t == "+1 more");
        }
    });

    private static IEnumerable<string> FindText(DependencyObject root)
    {
        if (root is TextBlock tb) yield return tb.Text;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject d)
                foreach (string t in FindText(d)) yield return t;
    }
}

[Collection(WpfCollection.Name)]
public sealed class AiProviderBadgeTests(WpfFixture wpf)
{
    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    [InlineData("cursor")]
    [InlineData("gemini")]
    [InlineData("copilot")]
    public void BadgeUsesBrandColorOrTheMonochromeFallback(string id) => wpf.Run(() =>
    {
        var ink = System.Windows.Media.Brushes.Black;
        var colored = (Viewbox)MochiDock.Helpers.AiProviderIcons.CreateBadge(id, 14, ink);
        var mono = (Viewbox)MochiDock.Helpers.AiProviderIcons.CreateBadge(id, 14, ink, monochrome: true, rightMargin: 7);
        Assert.Equal(14, colored.Width);
        Assert.Equal(7, mono.Margin.Right);
        var monoFill = ((System.Windows.Shapes.Path)((Canvas)mono.Child).Children[0]).Fill;
        Assert.Same(ink, monoFill);
        if (id != "cursor") // Cursor has no brand color: it always follows the text color.
            Assert.NotSame(ink, ((System.Windows.Shapes.Path)((Canvas)colored.Child).Children[0]).Fill);
    });

    [Fact]
    public void UnknownProviderGivesAnEmptyBadge() => wpf.Run(() =>
    {
        var badge = (FrameworkElement)MochiDock.Helpers.AiProviderIcons.CreateBadge("nope", 14, System.Windows.Media.Brushes.Black);
        Assert.Equal(0, badge.Width);
    });
}
