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
    public DateTime CopiedAt { get; set; } = DateTime.Now;
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPinned)));
        }
    }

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
    public string PreviewText => Text.Length > 80 ? Text.Substring(0, 80).Replace("\r", " ").Replace("\n", " ") + "..." : Text.Replace("\r", " ").Replace("\n", " ");
    public string TooltipText => Text.Length > 600 ? Text.Substring(0, 600) + "…" : Text;
    public string FormattedTime => CopiedAt.ToString("HH:mm");
}
