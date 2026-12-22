using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Tests;

public class QuickAddTaskPolicyTests
{
    [Theory]
    [InlineData(true, false, QuickAddTaskAction.OpenToday)]
    [InlineData(false, false, QuickAddTaskAction.NeedsTodayTab)]
    [InlineData(true, true, QuickAddTaskAction.IgnoreWhileGaming)]   // never steal keyboard focus from a game
    [InlineData(false, true, QuickAddTaskAction.IgnoreWhileGaming)]
    public void DecideOpensTodayOnlyWhenItCan(bool todayTabOn, bool gaming, QuickAddTaskAction expected) =>
        Assert.Equal(expected, QuickAddTaskPolicy.Decide(todayTabOn, gaming));

    [Fact]
    public void DefaultHotkeyParsesAndDiffersFromTheOtherDefaults()
    {
        Assert.True(HotkeyParser.TryParse(QuickAddTaskPolicy.DefaultHotkey, out var hotkey, out string? error), error);
        Assert.Equal(QuickAddTaskPolicy.DefaultHotkey, hotkey.Text);
        // The fixed Script hotkey (Alt+Shift+S) uses other modifiers, so it cannot collide.
        string[] others = [HotkeyParser.Default, MicMute.DefaultHotkey, ScreenSelection.DefaultHotkey, PrivacyScreenPolicy.DefaultHotkey, AudioMixer.DefaultSwitchHotkey, WindowSizing.DefaultFlipHotkey,
            .. WindowSizing.Defaults().Select(p => p.Hotkey)];
        foreach (string other in others)
        {
            Assert.True(HotkeyParser.TryParse(other, out var o, out _));
            Assert.False(o.Modifiers == hotkey.Modifiers && o.VirtualKey == hotkey.VirtualKey, $"{other} collides with the quick-add default");
        }
    }

    [Fact]
    public void NewSettingsHaveTheShortcutOffWithTheDefaultKey()
    {
        var settings = new AppSettings();
        Assert.False(settings.EnableQuickAddTaskHotkey);
        Assert.Equal(QuickAddTaskPolicy.DefaultHotkey, settings.QuickAddTaskHotkey);
    }

    [Fact]
    public void BlankShortcutFromAnOldOrEditedFileFallsBackToTheDefault()
    {
        var settings = new AppSettings { QuickAddTaskHotkey = "  " };
        settings.Normalize();
        Assert.Equal(QuickAddTaskPolicy.DefaultHotkey, settings.QuickAddTaskHotkey);
    }

    [Fact]
    public void OldSettingsJsonWithoutTheKeysStillLoads()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"ShowTodayTab\":true}")!;
        settings.Normalize();
        Assert.False(settings.EnableQuickAddTaskHotkey);
        Assert.Equal(QuickAddTaskPolicy.DefaultHotkey, settings.QuickAddTaskHotkey);
    }
}
