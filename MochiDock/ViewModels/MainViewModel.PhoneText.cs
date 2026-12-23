using System.Windows;
using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.ViewModels;

/// <summary>Text between the phone and this PC, over Phone Drop: the page's text box fills the clipboard, and copied text can be offered there.</summary>
public partial class MainViewModel
{
    private void StartPhoneText()
    {
        _fileShelfService.PhoneTextReceived = TakePhoneText;
        _fileShelfService.SharedTextsChanged += () => OnPropertyChanged(nameof(PhoneDropHelp));
        // An item that was deleted, or went with the history, is taken back at once.
        _clipboardService.History.CollectionChanged += (_, _) =>
        {
            var offered = _fileShelfService.SharedTexts;
            if (offered.Any(i => !_clipboardService.History.Contains(i))) _fileShelfService.SetSharedTexts(offered.Where(_clipboardService.History.Contains).ToList());
        };
    }

    private bool TakePhoneText(string text)
    {
        if (!_clipboardService.CopyToClipboard(new ClipboardHistoryItem { Text = text })) return false;
        ShowCapsuleNotice(CapsuleNoticeKind.PhoneText, "Text from your phone copied · Paste it with Ctrl+V");   // not the text: others may see the screen
        NotifyHardwareNotice(raiseCompanionSpeech: false);
        return true;
    }

    /// <summary>
    /// Offers a copied text on the Phone Drop page, or takes it back. While Phone Drop is not running the File Shelf opens, because
    /// that is where it is started.
    /// </summary>
    public void ShareClipboardText(ClipboardHistoryItem item, bool share)
    {
        var others = _fileShelfService.SharedTexts.Where(i => i != item);
        _fileShelfService.SetSharedTexts((share ? others.Append(item) : others).ToList());
        if (share && !IsPhoneDropRunning && ShowFileShelfTab) ShowFileShelf();
    }

    /// <summary>The line under the Phone Drop buttons; it names offered text, which is not in the list of files below it.</summary>
    public string PhoneDropHelp => _fileShelfService.SharedTexts is { Count: > 0 } texts
        ? $"On the phone page: {(texts.Count == 1 ? $"“{Shorten(texts[0].PreviewText, 60)}”" : $"{texts.Count} copied texts")}. {(IsPhoneDropRunning ? "Scan the code with your phone to get it." : "Start Phone Drop, then scan the code with your phone.")}"
        : "Same Wi-Fi only. " + (IsPhoneDropRunning ? "Scan the code with your phone's camera, or copy the link to it;" : "Start it, then scan the code with your phone's camera;") + " approve each file here. Text goes to the clipboard. Only what is marked Send to phone can be opened there.";

    private static string Shorten(string text, int length) => text.Length <= length ? text : text[..(length - 1)].TrimEnd() + "…";
}
