using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// Text to and from a phone through the shared folder (Settings > Updates & Data > Link PCs > Phone clipboard). Only what is sent on purpose.
public partial class MainViewModel
{
    private ClipboardFolder? _clipboardFolder;
    private DispatcherTimer? _clipboardLinkTimer;
    private bool _clipboardLinkBusy;

    public bool EnableClipboardLink
    {
        get => _settings.EnableClipboardLink;
        set
        {
            if (_settings.EnableClipboardLink == value) return;
            UpdateSettings(x => x.EnableClipboardLink = value, SettingsApply.None);
            StartClipboardLink();
            OnPropertyChanged();
        }
    }
    /// <summary>"Send to phone" goes through the shared folder instead of Phone Drop.</summary>
    public bool ClipboardIsLinked => _settings.EnableClipboardLink && _settings.MyDaysFolder.Length > 0;

    /// <summary>Call after the folder or the setting changed too.</summary>
    private void StartClipboardLink()
    {
        OnPropertyChanged(nameof(ClipboardIsLinked));
        if (!ClipboardIsLinked) { _clipboardLinkTimer?.Stop(); _clipboardFolder = null; return; }
        _clipboardFolder ??= new ClipboardFolder(SettingsService.LinkId);
        if (_clipboardLinkTimer == null)
        {
            _clipboardLinkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _clipboardLinkTimer.Tick += (_, _) => UiAsync.Fire(LookForPhoneTextAsync, "ClipboardLink");
        }
        _clipboardLinkTimer.Start();
    }

    private async Task LookForPhoneTextAsync()
    {
        if (_clipboardLinkBusy || _clipboardFolder is not { } link) return;
        _clipboardLinkBusy = true;
        try
        {
            string folder = _settings.MyDaysFolder;
            var clip = await Task.Run(() => link.Look(folder));
            // Turned off or linked elsewhere in the meantime.
            if (clip != null && link == _clipboardFolder && folder == _settings.MyDaysFolder) TakePhoneText(clip.Text);
        }
        finally { _clipboardLinkBusy = false; }
    }

    /// <summary>Sends a copied text to the phone. The label in the row says how it went.</summary>
    public async Task SendClipboardTextAsync(ClipboardHistoryItem item)
    {
        if (_clipboardFolder is not { } link || item.Text is not { Length: > 0 } text) return;
        string folder = _settings.MyDaysFolder;
        item.SentLabel = text.Length > ClipboardLink.MaxLength ? "Too long to send" : await Task.Run(() => link.Send(folder, text)) ? "✓ Sent to phone" : "Folder not reachable";
        await Task.Delay(3000);
        item.SentLabel = null;
    }
}
