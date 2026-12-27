namespace MochiDock.Core;

/// <summary>
/// What MochiDock may hand to the Windows shell, and the exact Explorer arguments for it. MochiDock runs as Administrator, so
/// links and folders are opened through a normal-rights Explorer; this decides which links are allowed at all (some come from
/// calendar feeds and mail providers) and quotes paths so an argument can never turn into another Explorer switch.
/// </summary>
public static class ShellLaunchPolicy
{
    /// <summary>Web and mail links, and the app protocols MochiDock opens itself. Anything else (file:, ms-*, javascript:, ...) is refused.</summary>
    public static readonly IReadOnlySet<string> AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "http", "https", "mailto", "whatsapp", "discord", "mailspring",
    };

    public readonly record struct SafeLaunchUri
    {
        internal SafeLaunchUri(string value) => Value = value;
        public string Value { get; }
        public override string ToString() => Value;
    }

    /// <summary>
    /// The link as it is handed to the shell (escaped, so it cannot carry quotes or spaces), or false when it is not an
    /// absolute link with an allowed scheme. Web links must name a host.
    /// </summary>
    public static bool TryNormalizeUri(string? text, out SafeLaunchUri uri)
    {
        uri = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (text.Any(char.IsControl)) return false;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed) || !AllowedSchemes.Contains(parsed.Scheme)) return false;
        if (parsed.Scheme is "http" or "https" && string.IsNullOrEmpty(parsed.Host)) return false;
        var normalized = parsed.AbsoluteUri;
        if (normalized.Contains('"') || normalized.Any(char.IsWhiteSpace) || normalized.EndsWith('\\')) return false;
        uri = new SafeLaunchUri(normalized);
        return true;
    }

    /// <summary>The Explorer arguments that open a link with its default app: the link, quoted.</summary>
    public static string UriArguments(SafeLaunchUri normalizedUri) => Quote(normalizedUri.Value);

    /// <summary>Explorer arguments that open a folder, or null for a path that is not a full local or network path.</summary>
    public static string? OpenFolderArguments(string? path) => SafePath(path) is { } p ? Quote(p) : null;

    /// <summary>Explorer arguments that open a file as a double-click would, or null for an unusable path.</summary>
    public static string? OpenFileArguments(string? path) => SafePath(path) is { } p ? Quote(p) : null;

    /// <summary>Explorer arguments that open the file's folder with the file selected, or null for an unusable path.</summary>
    public static string? SelectFileArguments(string? path) => SafePath(path) is { } p ? "/select," + Quote(p) : null;

    /// <summary>Explorer arguments that start a Start-menu app by its AppUserModelID, or null for an unusable ID.</summary>
    public static string? AppsFolderArguments(string? appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId)) return null;
        var id = appUserModelId.Trim();
        if (id.Any(char.IsControl) || id.Any(char.IsWhiteSpace) || id.Contains('"') || id.Contains('\\') || id[0] is '/' or '-' || id.Contains("..")) return null;
        return Quote(@"shell:AppsFolder\" + id);
    }

    // A fully qualified path with no quote (Windows paths cannot contain one), in its full form and without a trailing
    // separator, so the closing quote is never preceded by a backslash. A drive root becomes "C:\." for the same reason.
    private static string? SafePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        path = path.Trim();
        if (path.Any(char.IsControl) || path.Contains('"') || !Path.IsPathFullyQualified(path)) return null;
        var full = Path.GetFullPath(path);
        var trimmed = full.TrimEnd('\\', '/');
        return trimmed.Length == 0 || trimmed.EndsWith(':') ? trimmed + "\\." : trimmed;
    }

    private static string Quote(string value) => "\"" + value + "\"";
}
