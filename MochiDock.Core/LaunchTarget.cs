namespace MochiDock.Core;

/// <summary>What one line of a scene's launch list opens: a link, a program, or a shortcut file.</summary>
public enum LaunchKind { Link, Program, Shortcut }

/// <summary>
/// One line of a scene's launch list, read into what to open and its arguments. Links follow <see cref="ShellLaunchPolicy"/>; a program is
/// a full path to an .exe, with arguments after it; a .lnk or .url file takes none. Everything else (scripts, documents, bare names) is
/// refused, so a line never means more than it says.
/// </summary>
public sealed record LaunchTarget(LaunchKind Kind, string Target, string Arguments = "")
{
    public const int MaxLength = 1000;

    /// <summary>A short name that is safe to show and log: the site or the file, without the path, query or arguments.</summary>
    public string Name => Kind == LaunchKind.Link
        ? Uri.TryCreate(Target, UriKind.Absolute, out var uri) ? uri.Host.Length > 0 ? uri.Host : uri.Scheme : "link"
        : Path.GetFileName(Target);

    public static bool TryParse(string? text, out LaunchTarget target, out string problem)
    {
        target = new(LaunchKind.Link, "");
        problem = "";
        string line = (text ?? "").Trim();
        if (line.Length == 0) { problem = "Type a link or a program's full path."; return false; }
        if (line.Length > MaxLength || line.Any(char.IsControl)) { problem = "This line is too long or has characters that cannot be used."; return false; }

        if (ShellLaunchPolicy.TryNormalizeUri(line, out var link)) { target = new(LaunchKind.Link, link.Value); return true; }

        line = Environment.ExpandEnvironmentVariables(line);
        string path, arguments;
        if (line[0] == '"')
        {
            int end = line.IndexOf('"', 1);
            if (end < 0) { problem = "The quote around the path is not closed."; return false; }
            path = line[1..end].Trim();
            arguments = line[(end + 1)..];
            if (arguments.Length > 0 && !char.IsWhiteSpace(arguments[0])) { problem = "Put a space between the path and what follows it."; return false; }
        }
        else (path, arguments) = SplitAtProgram(line);
        arguments = arguments.Trim();

        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (!Path.IsPathFullyQualified(path) || path.Contains('"') || extension is not (".exe" or ".lnk" or ".url"))
        {
            problem = "Use a web link, or the full path of an .exe, .lnk or .url file.";
            return false;
        }
        if (extension != ".exe" && arguments.Length > 0) { problem = "A shortcut file takes no arguments. Put them in the shortcut itself."; return false; }
        target = new(extension == ".exe" ? LaunchKind.Program : LaunchKind.Shortcut, Path.GetFullPath(path), arguments);
        return true;
    }

    // Without quotes the path ends at the first ".exe" followed by a space or the end, so "C:\Program Files\App\app.exe --x" reads as meant.
    private static (string Path, string Arguments) SplitAtProgram(string line)
    {
        for (int at = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); at >= 0; at = line.IndexOf(".exe", at + 4, StringComparison.OrdinalIgnoreCase))
            if (at + 4 == line.Length || char.IsWhiteSpace(line[at + 4])) return (line[..(at + 4)], line[(at + 4)..]);
        return (line, "");
    }
}
