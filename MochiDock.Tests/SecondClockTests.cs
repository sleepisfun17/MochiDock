using MochiDock.Core;

public class SecondClockTests
{
    static readonly DateTimeOffset Tokyo = new(2026, 12, 22, 16, 55, 0, TimeSpan.FromHours(9));

    [Theory]
    [InlineData("Jakarta", "Jakarta 14:55")]
    [InlineData(" jakarta ", "Jakarta 14:55")]
    [InlineData("New York", "New York 02:55")]
    [InlineData("Honolulu", "Honolulu Mon 21:55")]     // still the day before
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("Atlantis", "")]
    public void ShowsTheTimeThere(string? city, string text) => Assert.Equal(text, SecondClock.Text(city, Tokyo));

    [Fact]
    public void FollowsSummerTimeAndKnowsEveryCity()
    {
        Assert.Equal("London 13:00", SecondClock.Text("London", new DateTimeOffset(2026, 7, 1, 12, 0, 0, TimeSpan.Zero)));
        Assert.All(SecondClock.Cities, c => Assert.StartsWith(c, SecondClock.Text(c, Tokyo)));
    }
}
