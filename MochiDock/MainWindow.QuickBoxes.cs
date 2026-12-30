using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.Views;

namespace MochiDock;

/// <summary>The boxes over any app: the command box and the clipboard picker, opened by a shortcut, and the one that turns a message into a task. One is open at a time.</summary>
public partial class MainWindow
{
    private static readonly System.Windows.Media.Geometry DoneNoticeGeometry = FreezeNoticeGeometry("M9,16.2L4.8,12L3.4,13.4L9,19L21,7L19.6,5.6Z");
    private QuickBoxWindow? _quickBox;

    // False when the shortcut only closes the open box, or must leave a game or the privacy screen alone.
    private bool CanOpenQuickBox()
    {
        if (_quickBox is { } open) { open.CloseBox(); return false; }
        return !_privacyScreen.IsActive && !_viewModel.IsGamingSessionActive;
    }

    private QuickBoxWindow NewQuickBox(string title, string? placeholder)
    {
        double scale = _viewModel.EffectiveInterfaceScalePercent / 100.0;
        var box = _quickBox = new QuickBoxWindow(title, placeholder, _viewModel.CapsuleTheme, _viewModel.Settings.ExcludeFromScreenCapture, scale);
        box.Closed += (_, _) => { if (_quickBox == box) _quickBox = null; };
        return box;
    }

    private void OpenCommandBox()
    {
        if (!CanOpenQuickBox()) return;
        var box = NewQuickBox("Command box", "Timer, task, amount, calculation, scene, tab, game or setting");
        void Read(string text)
        {
            var reading = _viewModel.ReadCommand(text);
            box.Show(reading.Options.Select(o => new QuickBoxRow(o.Text, o.Action, o)), reading.Options.Count > 1 ? "↑ ↓ to choose another · Enter to confirm" : reading.Hint);
        }
        box.Typed += Read;
        box.Take = row =>
        {
            var option = (CommandOption)row.Item;
            box.GiveKeyboardBack = option.Kind is not (CommandKind.OpenPage or CommandKind.OpenTab or CommandKind.StartGame) && !SceneOpensApps(option);
            switch (option.Kind)
            {
                case CommandKind.Microphone: ToggleMicrophone(); return null;
                case CommandKind.OpenTab: _viewModel.OpenTab(option.Value); ActivateForKeyboard(); return null;
                case CommandKind.StartGame: StartGame(option); return null;
            }
            var (notice, problem) = _viewModel.RunCommand(option);
            if (!string.IsNullOrEmpty(notice)) ShowResolutionNotice(notice, icon: DoneNoticeGeometry);
            return problem;
        };
        Read("");
        box.Open();
    }

    // Asked for by a click in the dock, so a running game does not matter. The dock closes: it could cover the box.
    private void OpenMessageTaskBox(MessageTask message)
    {
        if (_privacyScreen.IsActive) return;
        _quickBox?.CloseBox();
        _viewModel.IsExpanded = false;
        var box = NewQuickBox("Add a task", "What to do, and when, such as tomorrow 10:00");
        box.Typed += text =>
        {
            var options = message.Options(text, DateTime.Now);
            box.Show(options.Select(o => new QuickBoxRow(o.Text, o.Action, o)),
                options.Count > 1 ? "↑ ↓ to choose with or without the date · Enter to add" : options.Count == 1 ? "Add a day or time if you want, such as tomorrow 10:00 · Enter to add" : "Type what to do");
        };
        box.Take = row => { ShowResolutionNotice(_viewModel.AddMessageTask(message, (CommandOption)row.Item), icon: DoneNoticeGeometry); return null; };
        box.Fill(message.Title);
        box.Open();
    }

    private void StartGame(CommandOption game) => UiAsync.Fire(async () =>
    {
        ShowResolutionNotice("Starting " + game.Text, icon: DoneNoticeGeometry);
        string problem = await ViewModels.MainViewModel.StartGameAsync(game.Value);
        if (problem.Length > 0 && !_windowClosed) ShowResolutionNotice(problem, icon: TextNoticeGeometry);
    }, "CommandBox");

    private void OpenClipboardPicker()
    {
        if (!CanOpenQuickBox()) return;
        if (!_viewModel.ShowClipboardTab) { ShowResolutionNotice("Turn on the Clipboard tab to paste from it", icon: TextNoticeGeometry); return; }
        var history = _viewModel.ClipboardHistory;
        if (history.Count == 0) { ShowResolutionNotice("Nothing copied yet", icon: TextNoticeGeometry); return; }

        var box = NewQuickBox("Paste from the clipboard history", null);
        ClipboardHistoryItem? chosen = null;
        box.Take = row => { chosen = (ClipboardHistoryItem)row.Item; return null; };
        box.Closed += (_, _) => { if (chosen != null) UiAsync.Fire(() => PasteAsync(chosen, box.UsedBefore), "ClipboardPicker"); };
        box.Show(QuickBoxRows(history), "1–9, or ↑ ↓ and Enter, to paste · Esc to close");
        box.Open();
    }

    internal static IEnumerable<QuickBoxRow> QuickBoxRows(IReadOnlyList<ClipboardHistoryItem> history) =>
        ClipboardPolicy.PickerOrder(history.Select(i => i.IsPinned).ToList()).Select((index, row) => (Item: history[index], Row: row)).Select(x =>
            new QuickBoxRow(x.Item.IsNamed ? x.Item.Name + " · " + x.Item.PreviewText : x.Item.PreviewText, x.Item.IsPinned ? "Pinned" : x.Item.FormattedTime, x.Item, x.Row < 9 ? $"{x.Row + 1}" : "", x.Item.Thumbnail, HasNumbers: true));

    // The item goes on the clipboard and stays there, so it can be pasted by hand when the window did not take it.
    private async Task PasteAsync(ClipboardHistoryItem item, IntPtr window)
    {
        if (!_viewModel.ClipboardServiceInstance.CopyToClipboard(item)) ShowResolutionNotice("The clipboard is busy. Try again", icon: TextNoticeGeometry);
        else if (!await ForegroundApp.PasteAsync(window) && !_windowClosed) ShowResolutionNotice("Copied. Press Ctrl+V to paste", icon: TextNoticeGeometry);
    }
}
