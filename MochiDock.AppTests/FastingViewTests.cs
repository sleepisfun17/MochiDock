using System.Windows;
using System.Windows.Media;
using MochiDock.Core;
using MochiDock.Services;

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
