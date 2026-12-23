using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.ViewModels;

/// <summary>"Add as task" on a message or a copied text.</summary>
public partial class MainViewModel
{
    /// <summary>The dock window opens a box with the text, to edit it before it is added.</summary>
    public event Action<MessageTask>? MessageTaskRequested;

    public void RequestMessageTask(object? message)
    {
        if (ShowTodayTab && TaskFrom(message) is { } task) MessageTaskRequested?.Invoke(task);
    }

    internal static MessageTask? TaskFrom(object? message) => message switch
    {
        EmailNotification m => MessageTask.Create(m.Sender, m.ClientSource, m.Subject, m.BodyPreview),
        WhatsAppNotification m => MessageTask.Create(m.IsGroup ? Within(m.SenderName, m.GroupName, m.Sender) : m.Sender, "WhatsApp", null, m.Message),
        DiscordNotification m => MessageTask.Create(m.IsDirectMessage ? m.Sender : Within(m.Sender, m.ChannelOrServer, m.Sender), "Discord", null, m.Message),
        AppNotification m => string.IsNullOrWhiteSpace(m.Message) ? MessageTask.Create(null, m.AppName, m.Title, null) : MessageTask.Create(m.Title, m.AppName, null, m.Message),
        ClipboardHistoryItem { IsImage: false } m => MessageTask.Create(null, null, null, m.Text),
        _ => null
    };

    private static string Within(string person, string place, string otherwise) =>
        string.IsNullOrWhiteSpace(person) ? otherwise : string.IsNullOrWhiteSpace(place) || person == place ? person : $"{person} in {place}";

    /// <summary>Adds the chosen row: with its day when it shows one, otherwise exactly the text. Returns what to tell the user.</summary>
    public string AddMessageTask(MessageTask message, CommandOption option)
    {
        var task = option.When.Length > 0 ? _tasksService.AddTaskWithNaturalLanguage(option.Value, null, DateTime.Today) : _tasksService.AddPlainTask(option.Value);
        _tasksService.SetNote(task, message.NoteFor(option.Value));
        return "Task: " + option.Text + (option.When.Length > 0 ? " · " + option.When : "");
    }
}
