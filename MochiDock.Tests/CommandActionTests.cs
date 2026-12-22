using MochiDock.Core;

namespace MochiDock.Tests;

/// <summary>The command box beyond timers, tasks and money: units, days, cities, tabs, games, the microphone and the snooze.</summary>
public class CommandActionTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 9, 0, 0);   // a Wednesday
    private static readonly CommandContext All = new(Now, true, true, true, new Dictionary<string, decimal> { ["USD/IDR"] = 16000m, ["GBP/USD"] = 1.25m })
    {
        Tabs = [("Weather", "Weather"), ("Clipboard", "Clipboard"), ("Focus", "Focus"), ("FileShelf", "File shelf"), ("Games", "Games")],
        Games = [("riot:Valorant", "VALORANT"), ("C:\\g.lnk", "Stardew Valley")],
        MicrophoneMuted = false
    };

    private static CommandOption First(string text) => CommandInput.Read(text, All).Options[0];

    [Theory]
    [InlineData("5 miles in km", "5 mi = 8.05 km", "8.05")]
    [InlineData("5 in in cm", "5 in = 12.7 cm", "12.7")]
    [InlineData("180 cm in feet", "180 cm = 5.91 ft (5 ft 11 in)", "5.91")]
    [InlineData("5'11\"", "5 ft 11 in = 180.34 cm", "180.34")]
    [InlineData("5 ft 11 in to m", "5 ft 11 in = 1.8 m", "1.8")]
    [InlineData("70 f to c", "70 °F = 21.1 °C", "21.1")]
    [InlineData("-10c", "−10 °C = 14 °F", "14")]
    [InlineData("100 km/h to mph", "100 km/h = 62.14 mph", "62.14")]
    [InlineData("1.500 kg", "1,500 kg = 3,306.93 lb", "3306.93")]
    [InlineData("1 mm in km", "1 mm = 0.000001 km", "0.000001")]
    [InlineData("2 cups to ml", "2 cup = 473.18 ml", "473.18")]
    [InlineData("100 m2 to sq ft", "100 m² = 1,076.39 sq ft", "1076.39")]
    [InlineData("10 kilometer ke mil", "10 km = 6.21 mi", "6.21")]
    [InlineData("5 pounds in kg", "5 lb = 2.27 kg", "2.27")]
    public void UnitsAreConverted(string text, string shown, string copied)
    {
        var option = First(text);
        Assert.Equal((CommandKind.Convert, shown, copied), (option.Kind, option.Text, option.Value));
    }

    [Theory]
    [InlineData("5 kg in km")]
    [InlineData("5 km in km")]
    [InlineData("-5 km")]
    [InlineData("-300 c")]
    [InlineData("5 apples")]
    [InlineData("km")]
    [InlineData("Run 5 km")]
    public void OtherTextIsNoConversion(string text) => Assert.Null(UnitConverter.Convert(text));

    [Fact]
    public void MinutesAndMoneyKeepTheirMeaning()
    {
        Assert.Equal(CommandKind.Timer, First("10 m").Kind);
        Assert.StartsWith("£5", First("5 pounds").Text);
    }

    [Theory]
    [InlineData("days until 8 Feb", "47 days (6 weeks 5 d) until Mon 8 Feb 2027", "47")]
    [InlineData("how many days until friday?", "2 days until Fri 25 Dec 2026", "2")]
    [InlineData("days since 1 March", "297 days (42 weeks 3 d) since Sun 1 Mar 2026", "297")]
    [InlineData("days until 23 Dec", "That is today", "0")]
    [InlineData("45 days from now", "45 days from now is Sat 6 Feb 2027", "Sat 6 Feb 2027")]
    [InlineData("2 weeks ago", "2 weeks ago is Wed 9 Dec 2026", "Wed 9 Dec 2026")]
    public void QuestionsAboutDaysAreAnswered(string text, string shown, string copied)
    {
        var option = First(text);
        Assert.Equal((CommandKind.Answer, shown, copied), (option.Kind, option.Text, option.Value));
    }

    [Theory]
    [InlineData("time in tokyo", "Tokyo")]
    [InlineData("jam di jakarta", "Jakarta")]
    [InlineData("New York time", "New York")]
    [InlineData("time in sing", "Singapore")]
    public void TheTimeInAnotherCity(string text, string city)
    {
        var option = First(text);
        Assert.Equal((CommandKind.Answer, SecondClock.Text(city, new DateTimeOffset(Now))), (option.Kind, option.Text));
        Assert.Matches(@"^\d\d:\d\d$", option.Value);
    }

    [Theory]
    [InlineData("lunch time")]
    [InlineData("days until the party")]
    [InlineData("time in nowhere")]
    public void OtherTextIsNoQuestion(string text) => Assert.Null(DateQuestions.Answer(text, Now));

    [Theory]
    [InlineData("clipboard", CommandKind.OpenTab, "Clipboard")]
    [InlineData("open file", CommandKind.OpenTab, "FileShelf")]
    [InlineData("valor", CommandKind.StartGame, "riot:Valorant")]
    [InlineData("play stardew", CommandKind.StartGame, "C:\\g.lnk")]
    public void TabsAndGamesOpenByName(string text, CommandKind kind, string id)
    {
        var option = First(text);
        Assert.Equal((kind, id), (option.Kind, option.Value));
        Assert.Contains(CommandInput.Read(text, All).Options, o => o.Kind == CommandKind.Task);   // still possible
    }

    [Fact]
    public void ATabStandsBeforeItsSettings()
    {
        var kinds = CommandInput.Read("weather", All).Options.Select(o => o.Kind).ToList();
        Assert.Equal([CommandKind.OpenTab, CommandKind.OpenPage], kinds[..2]);
    }

    [Theory]
    [InlineData("mute mic", false, "Mute the microphone")]
    [InlineData("MUTE", false, "Mute the microphone")]
    [InlineData("mic", true, "Unmute the microphone")]
    [InlineData("unmute the microphone", true, "Unmute the microphone")]
    [InlineData("mute mic", null, "Mute the microphone")]
    public void TheMicrophone(string text, bool? muted, string shown)
    {
        var option = Assert.Single(CommandInput.Read(text, All with { MicrophoneMuted = muted }).Options);
        Assert.Equal((CommandKind.Microphone, shown), (option.Kind, option.Text));
    }

    // Enter must never do the opposite of what was typed.
    [Fact]
    public void AMicrophoneThatIsAlreadySoIsLeftAlone()
    {
        Assert.Equal((0, "The microphone is already muted"), Shown("mute mic", true));
        Assert.Equal((0, "The microphone is already on"), Shown("unmute", false));
        static (int, string) Shown(string text, bool muted) { var r = CommandInput.Read(text, All with { MicrophoneMuted = muted }); return (r.Options.Count, r.Hint); }
    }

    [Theory]
    [InlineData("snooze", "Snooze notifications until 10:00", "3600")]
    [InlineData("snooze 30 min", "Snooze notifications until 09:30", "1800")]
    [InlineData("snooze notifications for 20 hours", "Snooze notifications until Thu 05:00", "72000")]
    public void Snoozing(string text, string shown, string seconds)
    {
        var option = First(text);
        Assert.Equal((CommandKind.Snooze, shown, seconds), (option.Kind, option.Text, option.Value));
    }

    [Fact]
    public void ResumingIsOfferedOnlyDuringASnooze()
    {
        var on = CommandInput.Read("snooze off", All with { SnoozedUntil = Now.AddHours(1) }).Options[0];
        Assert.Equal((CommandKind.Snooze, "Resume notifications", "0"), (on.Kind, on.Text, on.Value));
        Assert.DoesNotContain(CommandInput.Read("unsnooze", All).Options, o => o.Kind == CommandKind.Snooze);
        Assert.DoesNotContain(CommandInput.Read("snooze alarm 10 min", All).Options, o => o.Kind == CommandKind.Snooze);
    }
}
