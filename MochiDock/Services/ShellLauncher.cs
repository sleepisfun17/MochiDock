using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Opens links, folders and apps for the user. MochiDock runs as Administrator, and a shell launch from it would start the
/// browser or app with that token too; while elevated, everything goes through Explorer started with the desktop shell's
/// normal-rights token instead (<see cref="DeElevatedProcessLauncher"/>). Links are checked by <see cref="ShellLaunchPolicy"/>
/// first. Every method logs a failure and returns false instead of throwing, so callers need no try/catch of their own.
/// </summary>
public static class ShellLauncher
{
    private static string ExplorerPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    /// <summary>Opens a web, mail or app link with its default app. Refuses links <see cref="ShellLaunchPolicy"/> does not allow.</summary>
    public static bool OpenUri(string? uri)
    {
        if (!ShellLaunchPolicy.TryNormalizeUri(uri, out var normalized))
        {
            AppLog.Warn("Shell", "Refused to open a link that is not a web, mail or known app link.");
            return false;
        }
        if (!DeElevatedProcessLauncher.IsElevated()) return ShellExecute(normalized.Value);
        return StartExplorer(ShellLaunchPolicy.UriArguments(normalized));
    }

    /// <summary>Opens a calendar meeting link after checking the conferencing allow-list.</summary>
    public static bool OpenMeetingLink(string? url) => AgendaLogic.IsJoinUrlAllowed(url) && OpenUri(url);

    /// <summary>Opens a folder in Explorer.</summary>
    public static bool OpenFolder(string? path) =>
        Directory.Exists(path) && ShellLaunchPolicy.OpenFolderArguments(path) is { } args && StartExplorer(args);

    /// <summary>Opens the file's folder in Explorer with the file selected.</summary>
    public static bool RevealFile(string? path) =>
        File.Exists(path) && ShellLaunchPolicy.SelectFileArguments(path) is { } args && StartExplorer(args);

    /// <summary>Selects a file when it exists, otherwise opens the folder (the path itself or its parent).</summary>
    public static bool Reveal(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (File.Exists(path)) return RevealFile(path);
        var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        return OpenFolder(folder);
    }

    /// <summary>
    /// Opens one line of a scene's launch list. A program without arguments and a shortcut file open through Explorer, as a double-click
    /// would (Windows can then ask for permission when the program needs it); a program with arguments starts directly with normal rights.
    /// </summary>
    public static bool Open(LaunchTarget target)
    {
        if (target.Kind == LaunchKind.Link) return OpenUri(target.Target);
        if (!File.Exists(target.Target)) { AppLog.Warn("Shell", $"{target.Name} was not found."); return false; }
        if (target.Arguments.Length == 0) return ShellLaunchPolicy.OpenFileArguments(target.Target) is { } args && StartExplorer(args);
        try
        {
            if (DeElevatedProcessLauncher.IsElevated())
            {
                using var _ = DeElevatedProcessLauncher.LaunchDeElevated(target.Target, target.Arguments, showConsole: true);
            }
            else
            {
                using var _ = Process.Start(new ProcessStartInfo(target.Target, target.Arguments) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target.Target) });
            }
            return true;
        }
        catch (Exception ex) { AppLog.Warn("Shell", ex); return false; }
    }

    /// <summary>Starts a Start-menu app by its AppUserModelID.</summary>
    public static bool OpenStartMenuApp(string? appUserModelId) =>
        ShellLaunchPolicy.AppsFolderArguments(appUserModelId) is { } args && StartExplorer(args);

    /// <summary>
    /// Starts an app by the name Windows registered for it under App Paths (for example "outlook.exe"). While elevated the
    /// registered full path is started with normal rights; false when the app is not registered.
    /// </summary>
    public static bool StartRegisteredApp(string exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName) ||
            exeName.Any(char.IsControl) ||
            Path.GetFileName(exeName) != exeName ||
            !exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            AppLog.Warn("Shell", $"Refused invalid registered app name: {exeName}");
            return false;
        }
        if (!DeElevatedProcessLauncher.IsElevated()) return ShellExecute(exeName);
        var path = RegisteredAppPath(exeName);
        if (path == null) { AppLog.Warn("Shell", $"{exeName} is not registered with Windows."); return false; }
        try { using var _ = DeElevatedProcessLauncher.LaunchDeElevated(path, ""); return true; }
        catch (Exception ex) { AppLog.Warn("Shell", ex); return false; }
    }

    /// <summary>Whether an app registered a handler for a link protocol (for example "whatsapp"), so opening such a link does something.</summary>
    public static bool HasProtocolHandler(string scheme)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(scheme);
            return key?.GetValue("URL Protocol") != null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    private static string? RegisteredAppPath(string exeName)
    {
        const string AppPaths = @"Software\Microsoft\Windows\CurrentVersion\App Paths\";
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = hive.OpenSubKey(AppPaths + exeName);
                if (key?.GetValue(null) is string value && Environment.ExpandEnvironmentVariables(value.Trim().Trim('"')) is { Length: > 0 } path && File.Exists(path))
                    return path;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return null;
    }

    private static bool StartExplorer(string arguments)
    {
        try
        {
            if (DeElevatedProcessLauncher.IsElevated())
            {
                using var _ = DeElevatedProcessLauncher.LaunchDeElevated(ExplorerPath, arguments);
            }
            else
            {
                using var _ = Process.Start(new ProcessStartInfo(ExplorerPath, arguments) { UseShellExecute = false });
            }
            return true;
        }
        catch (Exception ex) { AppLog.Warn("Shell", ex); return false; }
    }

    private static bool ShellExecute(string target)
    {
        try { using var _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); return true; }
        catch (Exception ex) { AppLog.Warn("Shell", ex); return false; }
    }
}
