namespace MochiDock.Core;

/// <summary>
/// Which saved passwords no longer belong to the server in the settings. Passwords are never in a settings file, but the server they
/// are sent to is: without this, importing someone else's file could send your saved password to a server of theirs.
/// </summary>
public static class SavedLoginPolicy
{
    /// <summary>The addresses in <paramref name="next"/> that sign in to a server they did not use in <paramref name="current"/>.</summary>
    public static IReadOnlyList<string> MovedMailAccounts(IEnumerable<ImapAccount?> current, IEnumerable<ImapAccount?> next)
    {
        var known = current.OfType<ImapAccount>().ToList();
        return next.OfType<ImapAccount>()
            .Where(a => !known.Any(k => ImapAccountPolicy.SameAccount(k, a.Address) && k.Port == a.Port
                && string.Equals(k.Host?.Trim(), a.Host?.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Select(a => a.Address.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>True when <paramref name="next"/> names another WhatsApp server: another scheme (https to http too), host or port.</summary>
    public static bool ServerMoved(string? current, string? next)
    {
        string to = SettingsValidation.NormalizeRemoteUrl(next);
        return to.Length > 0 && !string.Equals(Origin(SettingsValidation.NormalizeRemoteUrl(current)), Origin(to), StringComparison.OrdinalIgnoreCase);
    }

    private static string Origin(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? $"{uri.Scheme}://{uri.IdnHost}:{uri.Port}" : url;
}
