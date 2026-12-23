using MochiDock.Core;

namespace MochiDock.Tests;

public class SleepTimersTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 22, 0, 0);
    private static readonly CommandContext Off = new(Now, true, true, true, new Dictionary<string, decimal>())
    {
        Tabs = [("Music", "Music")],
        Pinned = [("a1", "address"), ("b2", "Bank 2")]
    };
    private static readonly CommandContext On = Off with { AwakeUntil = Now.AddHours(1), MusicOffAt = Now.AddMinutes(20) };

    [Theory]
    [InlineData("awake 1h", CommandKind.KeepAwake, "Keep the PC awake until 23:00", "3600")]
    [InlineData("keep awake for 90 min", CommandKind.KeepAwake, "Keep the PC awake until 23:30", "5400")]
    [InlineData("Stay awake", CommandKind.KeepAwake, "Keep the PC awake until Thu 00:00", "7200")]
    [InlineData("music off in 30 min", CommandKind.MusicOff, "Pause the music at 22:30", "1800")]
    [InlineData("music off", CommandKind.MusicOff, "Pause the music at 22:30", "1800")]
    [InlineData("stop the music in 1h", CommandKind.MusicOff, "Pause the music at 23:00", "3600")]
    [InlineData("sleep timer 45", CommandKind.MusicOff, "Pause the music at 22:45", "2700")]
    public void ALengthStartsIt(string text, CommandKind kind, string shown, string seconds)
    {
        var option = CommandInput.Read(text, Off).Options[0];
        Assert.Equal((kind, shown, seconds), (option.Kind, option.Text, option.Value));
    }

    [Theory]
    [InlineData("awake", CommandKind.KeepAwake)]
    [InlineData("awake off", CommandKind.KeepAwake)]
    [InlineData("music off", CommandKind.MusicOff)]
    [InlineData("sleep timer cancel", CommandKind.MusicOff)]
    public void WhileItRunsItCanBeStopped(string text, CommandKind kind)
    {
        var option = CommandInput.Read(text, On).Options[0];
        Assert.Equal((kind, "0"), (option.Kind, option.Value));
    }

    [Theory]
    [InlineData("awake off")]
    [InlineData("awake baby 10 min")]
    [InlineData("pause music")]
    [InlineData("Play music in 30 min")]
    [InlineData("awake 30h")]
    public void OtherTextIsSomethingElse(string text) =>
        Assert.DoesNotContain(CommandInput.Read(text, Off).Options, o => o.Kind is CommandKind.KeepAwake or CommandKind.MusicOff);

    [Fact]
    public void TheTimeLeftIsShort()
    {
        Assert.Equal("1 h 59 min left", SleepTimers.LeftText(TimeSpan.FromMinutes(118.2)));
        Assert.Equal("2 h left", SleepTimers.LeftText(TimeSpan.FromMinutes(119.9)));
        Assert.Equal("24 h left", SleepTimers.LeftText(TimeSpan.FromHours(23.5)));
        Assert.Equal("1 min left", SleepTimers.LeftText(TimeSpan.FromSeconds(5)));
    }

    [Theory]
    [InlineData("address", "a1")]
    [InlineData("ADDR", "a1")]
    [InlineData("copy address", "a1")]
    [InlineData("bank 2", "b2")]   // not a timer of two minutes
    public void APinnedTextIsFoundByItsName(string text, string id)
    {
        var option = CommandInput.Read(text, Off).Options[0];
        Assert.Equal((CommandKind.CopyPinned, id), (option.Kind, option.Value));
    }
}
