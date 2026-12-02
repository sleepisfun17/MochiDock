namespace MochiDock.Core;

public static class WhatsAppReplyGracePolicy
{
    public static readonly TimeSpan DefaultGraceDuration = TimeSpan.FromSeconds(6);

    public static string NormalizeChatKey(string? jid)
    {
        if (string.IsNullOrWhiteSpace(jid))
            return "";

        return jid
            .Replace("@s.whatsapp.net", "", StringComparison.OrdinalIgnoreCase)
            .Replace("@c.us", "", StringComparison.OrdinalIgnoreCase)
            .Replace("@lid", "", StringComparison.OrdinalIgnoreCase)
            .Replace("@g.us", "", StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    public static bool ShouldSuppressOutgoingEcho(
        string? graceJid,
        string? graceDeviceId,
        string? eventChatJid,
        string? eventDeviceId)
    {
        if (string.IsNullOrWhiteSpace(graceJid) || string.IsNullOrWhiteSpace(eventChatJid))
            return false;

        if (!GowaAccountPolicy.AppliesTo(graceDeviceId, eventDeviceId))
            return false;

        if (string.Equals(graceJid, eventChatJid, StringComparison.OrdinalIgnoreCase))
            return true;

        string cleanGrace = NormalizeChatKey(graceJid);
        string cleanEvent = NormalizeChatKey(eventChatJid);
        return !string.IsNullOrEmpty(cleanGrace)
            && !string.IsNullOrEmpty(cleanEvent)
            && (cleanEvent.Contains(cleanGrace, StringComparison.OrdinalIgnoreCase)
                || cleanGrace.Contains(cleanEvent, StringComparison.OrdinalIgnoreCase));
    }

    public static bool ShouldAutoDismissNow(
        bool hasPendingGrace,
        DateTimeOffset nowUtc,
        DateTimeOffset deadlineUtc,
        bool hasDraftText,
        bool isReplyFocused,
        bool isPointerOverCard) =>
        hasPendingGrace
        && !hasDraftText
        && !isReplyFocused
        && !isPointerOverCard
        && nowUtc >= deadlineUtc;

    public static bool ShouldSendOnEnter(bool isEnterKey, bool isShiftDown) =>
        isEnterKey && !isShiftDown;

    public static bool ShouldInsertNewline(bool isEnterKey, bool isShiftDown) =>
        isEnterKey && isShiftDown;

    public static bool ShouldPreserveActiveReplyTarget(bool hasCurrentWhatsApp, bool hasDraftText, bool isReplyFocused) =>
        hasCurrentWhatsApp && (hasDraftText || isReplyFocused);
}
