using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.ViewModels;

/// <summary>What the command box (one line of text, opened by a shortcut) understands and does.</summary>
public partial class MainViewModel
{
    public CommandReading ReadCommand(string text)
    {
        var markets = Fx?.Markets;
        var pairs = FxPairs.Where(p => markets?.ContainsKey(p) == true).ToDictionary(p => p, p => markets![p].Value);
        return CommandInput.Read(text, new CommandContext(DateTime.Now, ShowTodayTab, ShowPomodoroTab, ShowFxRatesTab, pairs));
    }

    /// <summary>Does it. Returns the notice for the capsule (empty when a window opens instead), or the problem that kept it from happening.</summary>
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
            default:
                return _clipboardService.CopyToClipboard(new ClipboardHistoryItem { Text = option.Value })
                    ? ("Copied " + option.Value, null) : (null, "The clipboard is busy. Try again");
        }
    }
}
