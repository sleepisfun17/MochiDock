using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Services;

/// <summary>What the WhatsApp card needs from the GOWA connection (implemented by <see cref="GowaService"/>; tests use a fake).</summary>
public interface IWhatsAppClient
{
    IReadOnlyList<GowaAccount> Accounts { get; }
    /// <summary>The mute or notify-list key for a chat: the chat id, scoped to the account when several are linked.</summary>
    string MuteKeyFor(string chatJid, string? deviceId);
    void AddMutedChat(string entry);
    void AddAllowedGroup(string entry);
    Task<List<WhatsAppNotification>> FetchRecentChatHistoryAsync(string chatJid, int limit = 10, string deviceId = "");
    Task<bool> SendReplyAsync(string toJid, string message, string deviceId = "");
    Task MarkChatReadAsync(string chatJid, IEnumerable<string> remoteIds, string deviceId = "");
    void OpenDashboard();
}
