using System;
using System.ComponentModel;

namespace MochiDock.Models;

public class ClipboardHistoryItem : INotifyPropertyChanged
{
    private bool _isPinned;
    private bool _isExpanded;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";

    // An image instead of text (Text stays empty). The thumbnail is a frozen bitmap; this file is also built without WPF.
    public byte[]? ImagePng { get; init; }
    public string ImageKey { get; init; } = "";
    public int ImageWidth { get; init; }
    public int ImageHeight { get; init; }
    public object? Thumbnail { get; init; }
    public bool IsImage => ImagePng != null;

    private string _readText = "";
    /// <summary>The text found in the image, once it was asked for: the search box finds the image by it.</summary>
    public string SearchText => (IsNamed ? _name + "\n" : "") + (IsImage ? PreviewText + " " + _readText : Text);
    public void SetReadText(string text) => _readText = text;

    public const string CopyTextLabel = "Copy text";
    private string _readLabel = CopyTextLabel;
    /// <summary>The label of the button that reads the text; it also says how that went.</summary>
    public string ReadLabel
    {
        get => _readLabel;
        set
        {
            if (_readLabel == value) return;
            _readLabel = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReadLabel)));
        }
    }

    public DateTime CopiedAt { get; set; } = DateTime.Now;
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPinned)));
            if (_name.Length > 0) NameChanged();
        }
    }

    private string _name = "";
    /// <summary>The user's name for a pinned item, such as "address". It is not used while the item is not pinned.</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            _name = value;
            NameChanged();
        }
    }
    public bool IsNamed => _isPinned && _name.Length > 0;
    public string NameLabel => IsNamed ? "Rename" : "Name";

    private void NameChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsNamed)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameLabel)));
    }

    private bool _isShared;
    /// <summary>Offered on the Phone Drop page.</summary>
    public bool IsShared
    {
        get => _isShared;
        set
        {
            if (_isShared == value) return;
            _isShared = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsShared)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShareLabel)));
        }
    }
    private string? _sentLabel;
    /// <summary>How sending to the phone through the shared folder went, for a moment.</summary>
    public string? SentLabel
    {
        get => _sentLabel;
        set
        {
            if (_sentLabel == value) return;
            _sentLabel = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShareLabel)));
        }
    }
    public string ShareLabel => SentLabel ?? (IsShared ? "✓ On phone page" : "Send to phone");

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ExpandToggleLabel)));
        }
    }

    public bool CanExpand => Text.Length > 80 || Text.IndexOfAny(new[] { '\r', '\n' }) >= 0;
    public string ExpandToggleLabel => IsExpanded ? "Show less" : "Show more";
    public string PreviewText => IsImage ? $"Image {ImageWidth} × {ImageHeight}" : Text.Length > 80 ? Text.Substring(0, 80).Replace("\r", " ").Replace("\n", " ") + "..." : Text.Replace("\r", " ").Replace("\n", " ");
    public string TooltipText => IsImage ? "Copy this image" : Text.Length > 600 ? Text.Substring(0, 600) + "…" : Text;
    public string FormattedTime => CopiedAt.ToString("HH:mm");
}
