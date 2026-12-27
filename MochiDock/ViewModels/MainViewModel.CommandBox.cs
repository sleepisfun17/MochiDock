using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>What the command box (one line of text, opened by a shortcut) understands and does.</summary>
public partial class MainViewModel
{
    public CommandReading ReadCommand(string text)
    {
        var markets = Fx?.Markets;
        var pairs = FxPairs.Where(p => markets?.ContainsKey(p) == true).ToDictionary(p => p, p => markets![p].Value);
        return CommandInput.Read(text, new CommandContext(DateTime.Now, ShowTodayTab, ShowPomodoroTab, ShowFxRatesTab, pairs)
        {
            Tabs = Core.HeaderTabOrder.All.Where(t => ValidCardAvailable(CardOf(t.Id).ToString())).Select(t => (t.Id.ToString(), t.Label)).ToList(),
            Games = ShowGamesTab ? CommandGames() : [],
            Scenes = EnabledScenes.Select(s => (s.Id, s.Name)).ToList(),
            MicrophoneMuted = _micMuted,
            SnoozedUntil = NotificationsSnoozedUntil,
            Pinned = ShowClipboardTab ? ClipboardHistory.Where(i => i.IsNamed).Select(i => (i.Id, i.Name)).ToList() : [],
            AwakeUntil = AwakeUntil,
            MusicOffAt = MusicOffAt
        });
    }

    private static IslandCardType CardOf(HeaderTabId tab) => tab switch
    {
        HeaderTabId.Stats => IslandCardType.Hardware,
        HeaderTabId.Focus => IslandCardType.Pomodoro,
        _ => Enum.Parse<IslandCardType>(tab.ToString())
    };

    /// <summary>Opens the dock on a tab, by its <see cref="HeaderTabId"/> name.</summary>
    public void OpenTab(string id)
    {
        if (!Enum.TryParse<HeaderTabId>(id, out var tab)) return;
        ClearTransientCompanionView();
        if (tab == HeaderTabId.Stats) ShowHardware();
        else if (tab == HeaderTabId.FileShelf) ShowFileShelf();
        else OpenCard(CardOf(tab));
    }

    // The same games, by the same names, as the Games tab. A Riot game is started through its saved account.
    private List<(string Id, string Name)> CommandGames()
    {
        var games = _settings.GameShortcuts.Select(g => (Id: g.Path, g.Name)).ToList();
        if (_settings.EnableRiotSwitcher) games.InsertRange(0, [("riot:" + RiotGame.LeagueOfLegends, "League of Legends"), ("riot:" + RiotGame.Valorant, "VALORANT")]);
        return games;
    }

    /// <summary>Starts a game of <see cref="CommandContext.Games"/>. Empty when it started, otherwise a message for the user.</summary>
    public static Task<string> StartGameAsync(string id) =>
        id.StartsWith("riot:", StringComparison.Ordinal) && Enum.TryParse<RiotGame>(id[5..], out var game)
            ? RiotAccountService.Instance.LaunchAsync(game)
            : Task.FromResult(GameLauncher.Launch(id));

    /// <summary>Does it; the dock window itself opens tabs, starts games and mutes the microphone. Returns the notice for the capsule (empty when a window opens instead), or the problem that kept it from happening.</summary>
    public (string? Notice, string? Problem) RunCommand(CommandOption option)
    {
        switch (option.Kind)
        {
            case CommandKind.Timer:
                return StartTimer(option.Value) is { } problem ? (null, problem) : ("Timer: " + option.Text, null);
            case CommandKind.Task:
                AddTask(option.Value, null, DateTime.Today);
                return ("Task: " + option.Text + (option.When.Length > 0 ? " · " + option.When : ""), null);
            case CommandKind.OpenPage:
                App.OpenSettings(option.Value);
                return ("", null);
            case CommandKind.Snooze:
                int seconds = int.Parse(option.Value, System.Globalization.CultureInfo.InvariantCulture);
                SnoozeNotifications(TimeSpan.FromSeconds(seconds));
                return (seconds == 0 ? "Notifications are on again" : NotificationSnooze.TrayLabel(NotificationsSnoozedUntil, DateTime.Now), null);
            case CommandKind.KeepAwake:
                var awake = TimeSpan.FromSeconds(int.Parse(option.Value, System.Globalization.CultureInfo.InvariantCulture));
                if (!KeepAwake(awake)) return (null, "Windows did not allow it. Try again");
                return (awake == TimeSpan.Zero ? "The PC can sleep again" : "Awake until " + SleepTimers.Clock(AwakeUntil!.Value, DateTime.Now), null);
            case CommandKind.MusicOff:
                PauseMusicIn(TimeSpan.FromSeconds(int.Parse(option.Value, System.Globalization.CultureInfo.InvariantCulture)));
                return (MusicOffAt is { } off ? "Music pauses at " + SleepTimers.Clock(off, DateTime.Now) : "The music keeps playing", null);
            case CommandKind.Scene:
                if (EnabledScenes.All(s => s.Id != option.Value)) return (null, "That scene is not there any more");
                ApplyScene(option.Value);   // the scene shows its own notice when it is done
                return ("", null);
            case CommandKind.CopyPinned:
                if (ClipboardHistory.FirstOrDefault(i => i.Id == option.Value) is not { } pinned) return (null, "It is not pinned any more");
                return _clipboardService.CopyToClipboard(pinned) ? ("Copied " + option.Text, null) : (null, "The clipboard is busy. Try again");
            default:
                return _clipboardService.CopyToClipboard(new ClipboardHistoryItem { Text = option.Value })
                    ? ("Copied " + option.Value, null) : (null, "The clipboard is busy. Try again");
        }
    }
}
