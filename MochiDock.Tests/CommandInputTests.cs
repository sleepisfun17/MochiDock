using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Tests;

public class CommandInputTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 0, 0);
    private static readonly Dictionary<string, decimal> Rates = new() { ["USD/IDR"] = 16000m, ["USD/JPY"] = 160m };
    private static readonly CommandContext All = new(Now, true, true, true, Rates);

    private static CommandOption First(string text) => CommandInput.Read(text, All).Options[0];

    [Theory]
    [InlineData("125000 * 11%", "125,000 × 11% = 13,750", "13750")]
    [InlineData("80.000 - 20%", "80,000 − 20% = 64,000", "64000")]
    [InlineData("80000 + 11%", "80,000 + 11% = 88,800", "88800")]
    [InlineData("11% of 125000", "11% × 125,000 = 13,750", "13750")]
    [InlineData("(12,5 + 7.5) × 3 =", "(12.5 + 7.5) × 3 = 60", "60")]
    [InlineData("2 + 3 * 4 - 10 / 5", "2 + 3 × 4 − 10 ÷ 5 = 12", "12")]
    [InlineData("-3 x -2", "−3 × −2 = 6", "6")]
    [InlineData("10/3", "10 ÷ 3 = 3.333333", "3.333333")]
    [InlineData("0.1+0.2", "0.1 + 0.2 = 0.3", "0.3")]
    public void CalculationsShowHowTheNumbersWereReadAndCopyThePlainResult(string text, string shown, string copied)
    {
        var option = First(text);
        Assert.Equal((CommandKind.Calculate, shown, copied), (option.Kind, option.Text, option.Value));
    }

    [Theory]
    [InlineData("5 / 0")]
    [InlineData("125000 *")]
    [InlineData("(2 + 3")]
    [InlineData("2 + 3)")]
    [InlineData("125000")]
    [InlineData("1..2 * 2")]
    [InlineData("99999999999999999999999999 * 99999999999999999999999999")]
    [InlineData("")]
    public void AnUnfinishedOrImpossibleCalculationIsNotOne(string text) => Assert.Null(Calculator.Evaluate(text));

    [Fact]
    public void VeryDeepBracketsAreRefused() => Assert.Null(Calculator.Evaluate(new string('(', 90) + "1+1" + new string(')', 90)));

    [Theory]
    [InlineData("5000 yen", "¥5,000 = $31.25 · Rp 500,000", "$31.25 · Rp 500,000")]
    [InlineData("$20 to idr", "$20 = Rp 320,000", "Rp 320,000")]
    public void MoneyIsConverted(string text, string shown, string copied)
    {
        var option = Assert.Single(CommandInput.Read(text, All).Options);
        Assert.Equal((CommandKind.Convert, shown, copied), (option.Kind, option.Text, option.Value));
    }

    // Enter must not turn an amount into a task just because it cannot be converted right now.
    [Fact]
    public void MoneyThatCannotBeConvertedSaysWhyAndOffersNothingElse()
    {
        var off = CommandInput.Read("5000 yen", All with { Rates = false });
        Assert.Empty(off.Options);
        Assert.Contains("FX rates tab", off.Hint);
        var loading = CommandInput.Read("5000 yen", All with { Pairs = new Dictionary<string, decimal>() });
        Assert.Empty(loading.Options);
        Assert.Equal("Wait for the rates to load", loading.Hint);
    }

    [Theory]
    [InlineData("tea 4 min", CommandKind.Timer, "Tea 4 min")]
    [InlineData("4m tea", CommandKind.Timer, "Tea 4 min")]
    [InlineData("25", CommandKind.Timer, "25 min")]
    [InlineData("pasta for 9 min", CommandKind.Timer, "Pasta 9 min")]
    [InlineData("Dentist tomorrow 10:00", CommandKind.Task, "Dentist", "Tomorrow 10:00 · Add task")]
    [InlineData("Review in 30 min", CommandKind.Task, "Review", "Today 09:30 · Add task")]
    [InlineData("Buy milk 2", CommandKind.Task, "Buy milk 2")]
    [InlineData("Pay 5000 yen to Sam", CommandKind.Task, "Pay 5000 yen to Sam")]
    [InlineData("Call Sam", CommandKind.Task, "Call Sam")]
    [InlineData("ocr", CommandKind.OpenPage, "Tabs & Modules")]
    [InlineData("charger", CommandKind.OpenPage, "Hardware & Power")]
    [InlineData("whatsapp", CommandKind.OpenPage, "WhatsApp")]
    [InlineData("prayer", CommandKind.OpenPage, "Weather & Prayer")]   // its title, before pages that only mention it
    public void EnterDoesTheMostLikelyThing(string text, CommandKind kind, string shown, string? action = null)
    {
        var option = First(text);
        Assert.Equal((kind, shown), (option.Kind, option.Text));
        if (action != null) Assert.Equal(action, option.Action);
    }

    [Theory]
    [InlineData("tea 4 min")]
    [InlineData("Review in 30 min")]
    [InlineData("Buy milk 2")]
    [InlineData("charger")]
    public void TheOtherMeaningsStayAvailable(string text)
    {
        var options = CommandInput.Read(text, All).Options;
        Assert.InRange(options.Count, 2, CommandInput.MaxOptions);
        Assert.Contains(options, o => o.Kind == CommandKind.Task && o.Value == text);
    }

    [Fact]
    public void AnythingWithWordsCanBecomeATaskOnlyWhileTheTodayTabIsOn()
    {
        var off = CommandInput.Read("Call Sam", All with { Tasks = false });
        Assert.Empty(off.Options);
        Assert.Equal("Turn on the Today tab to add tasks", off.Hint);
        Assert.Equal("Turn on the Focus tab to use timers", CommandInput.Read("25", All with { Timers = false }).Hint);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("12 *")]
    public void WithNothingToDoItShowsExamples(string text)
    {
        var reading = CommandInput.Read(text, All);
        Assert.Empty(reading.Options);
        Assert.Contains("tea 4 min", reading.Hint);
    }

    // The examples are promises: each one does something.
    [Fact]
    public void EveryExampleWorks() =>
        Assert.All(CommandInput.Examples.Split(" · "), example => Assert.NotEmpty(CommandInput.Read(example, All).Options));

    [Fact]
    public void DefaultHotkeyParsesAndDiffersFromTheOtherDefaults()
    {
        // The fixed Script hotkey (Alt+Shift+S) uses other modifiers, so it cannot collide.
        string[] all = [CommandInput.DefaultHotkey, ClipboardPolicy.DefaultPickerHotkey, HotkeyParser.Default, MicMute.DefaultHotkey, ScreenSelection.DefaultHotkey, ScreenColor.DefaultHotkey, PrivacyScreenPolicy.DefaultHotkey,
            AudioMixer.DefaultSwitchHotkey, WindowSizing.DefaultFlipHotkey, .. WindowSizing.Defaults().Select(p => p.Hotkey)];
        var keys = all.Select(text =>
        {
            Assert.True(HotkeyParser.TryParse(text, out var hotkey, out string? error), error);
            return (hotkey.Modifiers, hotkey.VirtualKey);
        }).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    // The setting keeps the name it had when the shortcut only added tasks.
    [Theory]
    [InlineData("{\"ShowTodayTab\":true}")]
    [InlineData("{\"QuickAddTaskHotkey\":\"  \"}")]
    public void TheShortcutIsOffWithTheDefaultKeyUnlessSaved(string json)
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;
        settings.Normalize();
        Assert.False(settings.EnableQuickAddTaskHotkey);
        Assert.Equal(CommandInput.DefaultHotkey, settings.QuickAddTaskHotkey);
    }
}
