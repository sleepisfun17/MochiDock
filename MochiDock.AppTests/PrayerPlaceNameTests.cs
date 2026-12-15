using MochiDock.Models;
using Xunit;

namespace MochiDock.AppTests;

public class PrayerPlaceNameTests
{
    [Theory]
    [InlineData("Irino, Hamamatsu", "中央区, 浜松市", "Irino, Hamamatsu", " · 中央区, 浜松市")]
    [InlineData("tokyo", "Tokyo", "tokyo", "")]
    [InlineData("", "Tokyo", "Tokyo", "")]
    public void ShowsTheTypedPlaceFirst(string typed, string found, string name, string suffix)
    {
        var schedule = new PrayerSchedule { TypedCity = typed, City = found };

        Assert.Equal(name, schedule.PlaceName);
        Assert.Equal(suffix, schedule.FoundPlaceSuffix);
        Assert.Equal(name + suffix, schedule.PlaceToolTip);
    }
}
