using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class FastingViewTests(WpfFixture wpf)
{
    // Tokyo with Muslim World League angles (Fajr 18°): short winter fasts, long summer ones.
    [Theory]
    [InlineData(12, 17, 11.0, 12.0)]
    [InlineData(6, 20, 16.0, 17.5)]
    public void FastLength_FollowsTheSeasonAtTheLocation(int month, int day, double atLeast, double atMost)
    {
        var length = FastingDayLength.Compute(35.68, 139.69, "Tokyo Standard Time", "MWL", new DateTime(2026, month, day));
        Assert.InRange(length.TotalHours, atLeast, atMost);
    }

    [Fact]
    public void FastLength_IsZeroForAnUnknownZone() =>
        Assert.Equal(TimeSpan.Zero, FastingDayLength.Compute(35.68, 139.69, "Not/AZone", "MWL", new DateTime(2026, 12, 17)));

    [Fact]
    public void TheFastingTabGrowsTheDockWithItsList() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            const double Chrome = 50;
            var view = new PrayerCardView();
            var list = (ItemsControl)view.FindName("FastingSuggestionsList");
            ((UIElement)view.FindName("FastingSwitch")).Visibility = Visibility.Visible;
            var frame = new Border { Child = view, Width = 620, Padding = new Thickness(14, 0, 14, 0) };
            frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
            int changes = 0;
            view.PreferredHeightChanged += () => changes++;
            double Dock() => PrayerCardView.DockHeight(Chrome, view.PreferredHeight);
            void Rows(int count) => list.ItemsSource = Enumerable.Range(0, count).Select(i => new { Header = $"12/{i + 10} · 11h 30m", Tags = "Monday", Date = new DateTime(2026, 12, i + 10), Tip = "", PlanVisibility = Visibility.Collapsed, CheckVisibility = Visibility.Visible, CheckEnabled = true, Done = false }).ToList();
            void Lay()
            {
                for (int i = 0; i < 2; i++)   // the second time at the height the first one asked for
                {
                    frame.Measure(new Size(620, Dock() - Chrome));
                    frame.Arrange(new Rect(0, 0, 620, Dock() - Chrome));
                    view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                    frame.UpdateLayout();
                }
            }
            void Open(string tab) { ((Button)view.FindName(tab)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Lay(); }
            var scroll = (ScrollViewer)view.FindName("FastingScroll");

            Lay();
            Assert.Equal(270, Dock());
            Rows(1);
            Open("FastingTabBtn");
            Assert.Equal(270, Dock());
            Rows(4);
            Lay();
            Assert.InRange(Dock(), 300, 409);
            Assert.Equal(0, scroll.ScrollableHeight);
            Rows(10);
            Lay();
            Assert.Equal(410, Dock());
            Assert.True(scroll.ScrollableHeight > 0);
            Assert.True(scroll.ViewportHeight > 200, $"{scroll.ViewportHeight}");
            CardPicture.Save(frame, 620, frame.ActualHeight, $"fasting-{theme}");
            int before = changes;
            Rows(2);
            Lay();
            Assert.Equal((410, before), (Dock(), changes));   // no shrinking under the mouse
            Open("ScheduleTabBtn");
            Assert.Equal(270, Dock());
            Open("FastingTabBtn");
            Assert.InRange(Dock(), 270, 320);
        }
    });

    // A mark drawn with a brush the theme does not have is invisible.
    [Fact]
    public void CalendarMarkBrushes_ExistInEveryTheme() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            foreach (string status in new[] { FastingPolicy.StatusPlanned, FastingPolicy.StatusDone })
                Assert.IsAssignableFrom<Brush>(Application.Current.TryFindResource(FastingPolicy.CalendarMark(status)!.Value.BrushKey));
            Assert.IsAssignableFrom<Brush>(Application.Current.TryFindResource(FastingPolicy.RamadanTintBrushKey));
        }
    });
}
