using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>Whether the microphone is muted (the capsule icon and the Controls tab), and copying text from the screen.</summary>
public partial class MainViewModel
{
    private MicrophoneService? _microphone;
    private bool? _micMuted;

    /// <summary>The mute state changed, here or in Windows. Raised on the UI thread.</summary>
    public event Action? MicMuteChanged;

    /// <summary>The capsule's icon: only while the microphone is muted, and only when the user wants it.</summary>
    public bool IsMicMutedIconVisible => _micMuted == true && _settings.ShowMicMutedIcon;

    private void StartMicrophone()
    {
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        var microphone = _microphone = new MicrophoneService();
        microphone.Changed += () => { if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => ShowMicMuted(microphone.Muted)); };
        microphone.Start();
    }

    private void ShowMicMuted(bool? muted)
    {
        if (_micMuted == muted) return;
        _micMuted = muted;
        OnPropertyChanged(nameof(IsMicMutedIconVisible));
        MicMuteChanged?.Invoke();
    }

    /// <summary>Mutes or unmutes the microphone and returns what to tell the user.</summary>
    public async Task<string> ToggleMicrophoneAsync()
    {
        if (_microphone is not { } microphone) return MicMute.NoticeText(null);
        bool? muted = await microphone.ToggleAsync();
        ShowMicMuted(muted);
        return MicMute.NoticeText(muted);
    }

    public void StopMicrophone() => _microphone?.Dispose();

    /// <summary>The Clipboard card's button; the dock window shows the displays to choose from.</summary>
    public event Action? ScreenTextRequested;
    public void RequestScreenText() => ScreenTextRequested?.Invoke();

    /// <summary>The Clipboard card's other button, for a color.</summary>
    public event Action? ScreenColorRequested;
    public void RequestScreenColor() => ScreenColorRequested?.Invoke();

    /// <summary>Copies a picked color, which also puts it in the history. Returns what to tell the user.</summary>
    public string CopyColor(string color) =>
        _clipboardService.CopyToClipboard(new ClipboardHistoryItem { Text = color }) ? "Copied " + color : "The clipboard is busy. Try again";

    /// <summary>Reads the text in a copied image and copies it (it then appears as an item of its own). Returns what to tell the user.</summary>
    public async Task<string> CopyTextFromImageAsync(ClipboardHistoryItem item)
    {
        var (text, message) = await CopyTextFromPictureAsync(item.ImagePng!);
        if (text != null) item.SetReadText(text);
        return message;
    }

    /// <summary>Reads the text in a PNG and copies it. The picture itself is not kept.</summary>
    public async Task<(string? Text, string Message)> CopyTextFromPictureAsync(byte[] png)
    {
        string? text = await Task.Run(() => ImageTextReader.ReadAsync(png));
        if (text == null) return (null, "Add a language with text recognition in Windows Settings");
        if (text.Length == 0) return (null, "No text found");
        return (text, _clipboardService.CopyToClipboard(new ClipboardHistoryItem { Text = text }) ? "Text copied" : "The clipboard is busy. Try again");
    }
}
