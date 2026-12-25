using System.Collections.ObjectModel;
using System.ComponentModel;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>The Email card's history, selection and mail actions. Call on the UI thread.</summary>
public sealed class EmailViewModel(INotificationCardHost host, IMailService mail) : INotifyPropertyChanged
{
    private const int MaxMessages = 10;

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<EmailNotification> Messages { get; } = new();
    public EmailNotification? Current { get; private set; }

    /// <summary>Whether the source can mark this message read on the server or in Outlook.</summary>
    public bool CanMarkCurrentRead => Current is { } email && mail.CanMarkAsRead(email);

    /// <summary>A mail source was turned on or off.</summary>
    public void RefreshMarkRead() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanMarkCurrentRead)));

    public string MarkReadTooltip =>
        string.Equals(Current?.ClientSource, "Webmail", StringComparison.OrdinalIgnoreCase)
            ? "Mark this email as read on the mail server"
            : $"Mark this email as read in {Current?.ClientSource ?? "Outlook"}";

    public void Receive(EmailNotification message, bool shown)
    {
        Messages.Insert(0, message);
        while (Messages.Count > MaxMessages) Messages.RemoveAt(Messages.Count - 1);
        SetCurrent(message, shown);
    }

    public void SelectMessage(EmailNotification? message)
    {
        if (message is null || ReferenceEquals(Current, message)) return;
        SetCurrent(message);
    }

    public void DismissMessage(EmailNotification? message)
    {
        if (message is not null) Messages.Remove(message);
        if (Messages.Count > 0) SetCurrent(Messages[0]);
        else Dismiss();
    }

    public void Dismiss()
    {
        SetCurrent(null);
        Messages.Clear();
        host.NotificationCardCleared(IslandCardType.Email);
    }

    public void Open()
    {
        if (Current is not { } email) return;
        mail.OpenEmail(email);
        Dismiss();
        host.CollapseNotificationDock();
    }

    /// <summary>Opens the newest email from the summary without dismissing the card history.</summary>
    public bool OpenNewest()
    {
        if (Messages.Count == 0) return false;
        mail.OpenEmail(Messages[0]);
        return true;
    }

    public void MarkCurrentRead()
    {
        if (Current is not { } email) return;
        mail.MarkAsRead(email);
        DismissMessage(email);
    }

    public void CopyVerificationCode()
    {
        if (Current?.ExtractedVerificationCode is not { } code || string.IsNullOrWhiteSpace(code)) return;
        try { System.Windows.Clipboard.SetDataObject(code); }
        catch (Exception ex) { AppLog.Warn("ViewModel", ex); }
    }

    private void SetCurrent(EmailNotification? message, bool shown = true)
    {
        Current = message;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Current)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MarkReadTooltip)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanMarkCurrentRead)));
        host.NotificationCardCurrentChanged(IslandCardType.Email, message is not null, shown);
    }
}
