using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class AiLimitChartViewTests(WpfFixture wpf)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DrawsBothLimitsAndFitsANarrowCard() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var samples = Enumerable.Range(0, 600).Select(i => new LimitSample(Now.AddMinutes(-10 * i), "", i % 30 / 29.0, i % 200 / 250.0));
            var view = new AiLimitChartView("Gemini", samples, 7, Now);
            view.Measure(new Size(250, double.PositiveInfinity));
            view.Arrange(new Rect(0, 0, 250, view.DesiredSize.Height));
            view.UpdateLayout();
            Assert.NotNull(view.Geometry);
            Assert.InRange(view.DesiredSize.Height, 80, 115);
            var plot = view.Children.OfType<Canvas>().Single();
            Assert.Contains(plot.Children.OfType<Polyline>(), l => ReferenceEquals(l.Stroke, Application.Current.FindResource("IslandBlueBrush")));
            Assert.Contains(plot.Children.OfType<Polyline>(), l => ReferenceEquals(l.Stroke, Application.Current.FindResource("IslandOrangeBrush")));
        }
    });

    [Fact]
    public void TooFewReadingsSaySo() => wpf.Run(() =>
    {
        AppResources.Load();
        var view = new AiLimitChartView("", new[] { new LimitSample(Now, "", .5, .5) }, 1, Now);
        Assert.Contains(view.Children.OfType<TextBlock>(), t => t.Text == "Not enough readings in the last 24h yet");
        Assert.Empty(view.Children.OfType<Canvas>());
    });

    [Fact]
    public void SavedReadingsComeBackByGroup()
    {
        string path = System.IO.Path.Combine(TestDataIsolation.Root, "history-chart.json");
        var history = new AiLimitHistory(path);
        history.Record("antigravity", [new("Gemini, 5 hours", .2, ""), new("Gemini, 7 days", .3, ""), new("Claude, 5 hours", .4, ""), new("Claude, 7 days", .5, "")], Now);
        var read = new AiLimitHistory(path).Read("antigravity");
        Assert.Equal(new[] { "Claude", "Gemini" }, read.Select(r => r.Key));
        Assert.Equal(new LimitSample(Now, "Gemini", .2, .3), read[1].Samples.Single());
        Assert.Empty(history.Read("codex"));
    }
}
