namespace MochiDock.Core;

/// <summary>Stores unsent WhatsApp reply drafts keyed by normalized (deviceId, chatJid) so read receipts or chat switches never cross-wire drafts.</summary>
public sealed class WhatsAppDraftStore
{
    private readonly Dictionary<string, string> _drafts = new(StringComparer.OrdinalIgnoreCase);

    public static string Key(string? deviceId, string? chatJid)
    {
        string dev = (deviceId ?? "").Trim();
        string chat = WhatsAppReplyGracePolicy.NormalizeChatKey(chatJid);
        return $"{dev}|{chat}";
    }

    public string Get(string? deviceId, string? chatJid)
    {
        if (string.IsNullOrWhiteSpace(chatJid)) return "";
        return _drafts.TryGetValue(Key(deviceId, chatJid), out var text) ? text : "";
    }

    public void Set(string? deviceId, string? chatJid, string? text)
    {
        if (string.IsNullOrWhiteSpace(chatJid)) return;
        string key = Key(deviceId, chatJid);
        if (string.IsNullOrWhiteSpace(text)) _drafts.Remove(key);
        else _drafts[key] = text;
    }

    public void Clear(string? deviceId, string? chatJid)
    {
        if (string.IsNullOrWhiteSpace(chatJid)) return;
        _drafts.Remove(Key(deviceId, chatJid));
    }

    public bool HasDraft(string? deviceId, string? chatJid) =>
        !string.IsNullOrWhiteSpace(Get(deviceId, chatJid));

    public void ClearAll() => _drafts.Clear();
}
