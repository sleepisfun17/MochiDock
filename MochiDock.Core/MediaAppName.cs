namespace MochiDock.Core;

/// <summary>Names a media source that reports a Firefox-style install hash instead of a readable app id.</summary>
public static class MediaAppName
{
    /// <summary>Firefox-based browsers use a 64-bit hash in hex, such as "308046B0AF4A39CB", as their app id.</summary>
    public static bool IsMozillaHash(string? appId) =>
        appId is { Length: >= 14 and <= 16 } && appId.All(Uri.IsHexDigit);

    /// <summary>"C:\Program Files\Zen Browser" gives "Zen Browser" and "...\Mozilla Firefox" gives "Firefox".</summary>
    public static string FromInstallFolder(string? folder)
    {
        string name = (folder ?? "").TrimEnd('\\', '/');
        name = name[(name.LastIndexOfAny(['\\', '/']) + 1)..].Trim();
        if (name.StartsWith("Mozilla ", StringComparison.OrdinalIgnoreCase)) name = name["Mozilla ".Length..];
        return name.Length == 0 || name.EndsWith(':') ? "Browser" : name;
    }
}
