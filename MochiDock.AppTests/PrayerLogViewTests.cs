using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class PrayerLogViewTests(WpfFixture wpf)
{
    [Fact]
    public void ClickingMarksAPrayerAndLaterOnesWait() => wpf.Run(() =>
    {
        AppResources.Load();
        var today = new DateTime(2026, 12, 22);
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var data = new PrayerLogData();
            for (int d = 1; d < 7; d++) for (int p = 0; p < 5; p++) PrayerLog.Set(data, today.AddDays(-d), p, PrayerMark.Prayed);
            PrayerLog.Set(data, today.AddDays(-3), 0, PrayerMark.Missed);
            PrayerLog.Set(data, today.AddDays(-5), 0, PrayerMark.Missed);
            var view = new PrayerCardView();
            void Draw() => view.BuildLog(data, today, [true, true, false, false, false], Draw);
            Draw();
            Button Cell(string prayer) => ((Grid)view.FindName("LogGrid")).Children.OfType<Button>()
                .Single(b => AutomationProperties.GetName(b).StartsWith($"{prayer} · {DateDisplay.Short(today)} "));
            void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            string Summary() => ((TextBlock)view.FindName("LogSummaryText")).Text;

            Assert.Equal("Last 7 days: 28 of 32 prayed", Summary());
            Assert.False(Cell("Asr").IsEnabled);
            Click(Cell("Fajr"));
            Assert.Equal(PrayerMark.Prayed, PrayerLog.Get(data, today, 0));
            Click(Cell("Dhuhr"));
            Click(Cell("Dhuhr"));
            Assert.Equal(PrayerMark.Missed, PrayerLog.Get(data, today, 1));
            var owed = ((Panel)view.FindName("LogOwedPanel")).Children.OfType<Button>().ToArray();
            Assert.Equal("Fajr 2,Dhuhr 1", string.Join(",", owed.Select(b => b.Content)));
            Click(owed[0]);
            Assert.Equal(PrayerMark.MadeUp, PrayerLog.Get(data, today.AddDays(-5), 0));
            Assert.Equal("Last 7 days: 30 of 32 prayed", Summary());

            ((UIElement)view.FindName("SchedulePanel")).Visibility = Visibility.Collapsed;
            ((UIElement)view.FindName("LogPanel")).Visibility = Visibility.Visible;
            var frame = new Border { Child = view, Padding = new Thickness(14) };
            frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
            frame.Measure(new Size(620, double.PositiveInfinity));
            Assert.InRange(view.DesiredSize.Height, 150, 270);   // the card's height
            if (Environment.GetEnvironmentVariable("MOCHIDOCK_CAPTURE") is not { Length: > 0 } folder) continue;
            frame.Arrange(new Rect(0, 0, 620, frame.DesiredSize.Height));
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);   // bindings
            var bitmap = new RenderTargetBitmap(930, (int)(frame.DesiredSize.Height * 1.5), 144, 144, PixelFormats.Pbgra32);
            bitmap.Render(frame);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(folder, $"prayer-log-{theme}.png"));
            encoder.Save(file);
        }
    });
}
