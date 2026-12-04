using System.Collections.ObjectModel;
using System.ComponentModel;
using MochiDock.Models;

namespace MochiDock.ViewModels;

/// <summary>The Discord card's history, selection and Action Center removal. Call on the UI thread.</summary>
public sealed class DiscordViewModel(INotificationCardHost host, Action openDiscord) : INotifyPropertyChanged
{
    private const int MaxMessages = 10;

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<DiscordNotification> Messages { get; } = new();
    public DiscordNotification? Current { get; private set; }

    public void Receive(DiscordNotification message, bool shown)
    {
        Messages.Insert(0, message);
        while (Messages.Count > MaxMessages) Messages.RemoveAt(Messages.Count - 1);
        SetCurrent(message, shown);
    }

    public void SelectMessage(DiscordNotification? message)
    {
        if (message is null || ReferenceEquals(Current, message)) return;
        SetCurrent(message);
    }

    public void DismissMessage(DiscordNotification? message)
    {
        if (message is not null) Messages.Remove(message);
        if (Messages.Count > 0) SetCurrent(Messages[0]);
        else Dismiss();
    }

    /// <summary>Drops the matching message when its Windows toast leaves Action Center.</summary>
    public void RemoveToast(uint toastId)
    {
        var message = Messages.FirstOrDefault(item => item.ToastId == toastId);
        if (message is not null) DismissMessage(message);
    }

    public void Dismiss()
    {
        SetCurrent(null);
        Messages.Clear();
        host.NotificationCardCleared(IslandCardType.Discord);
    }

    public void Open()
    {
        openDiscord();
        Dismiss();
        host.CollapseNotificationDock();
    }

    private void SetCurrent(DiscordNotification? message, bool shown = true)
    {
        Current = message;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Current)));
        host.NotificationCardCurrentChanged(IslandCardType.Discord, message is not null, shown);
    }
}
