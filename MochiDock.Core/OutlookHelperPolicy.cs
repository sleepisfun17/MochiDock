using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MochiDock.Core;

/// <summary>
/// Finds the Outlook helper beside the running app. The installer puts it in the app folder; builds and the portable publish put
/// it in <c>OutlookHelper\</c>. Only a complete copy counts: an apphost <c>.exe</c> without its <c>.dll</c> starts, fails at once
/// (Windows logs ".NET Runtime" event 1023) and would be started again and again.
/// </summary>
public static class OutlookHelperLocator
{
    public const string ExeName = "MochiDock.OutlookHelper.exe";
    public const string SubFolder = "OutlookHelper";

    static readonly string[] RequiredFiles = [ExeName, "MochiDock.OutlookHelper.dll", "MochiDock.OutlookHelper.runtimeconfig.json"];

    /// <summary>The full path of the helper to start, or null when no complete copy is under <paramref name="appDirectory"/>.</summary>
    public static string? Find(string appDirectory, Func<string, bool> fileExists)
    {
        if (string.IsNullOrWhiteSpace(appDirectory) || !Path.IsPathFullyQualified(appDirectory)) return null;
        foreach (string directory in new[] { appDirectory, Path.Combine(appDirectory, SubFolder) })
        {
            if (RequiredFiles.All(name => fileExists(Path.Combine(directory, name))))
                return Path.Combine(directory, ExeName);
        }
        return null;
    }
}

/// <summary>
/// Backoff and circuit breaker for restarting the helper. A session that completed the handshake and then lasted at least
/// <see cref="HealthyRun"/> clears the count. Anything shorter (no start, no hello, early exit) is a failure: the wait doubles,
/// and after <see cref="MaxFailures"/> failures in a row the circuit opens and nothing is started until a new policy is made.
/// </summary>
public sealed class HelperRestartPolicy
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan HealthyRun = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(60);

    public int Failures { get; private set; }
    public bool IsOpen => Failures >= MaxFailures;

    /// <summary>Records a finished session and returns how long to wait before the next start, or null to give up.</summary>
    /// <param name="connectedFor">Time from the helper's hello to the end of the session; null when it never said hello.</param>
    public TimeSpan? RecordExit(TimeSpan? connectedFor)
    {
        if (connectedFor >= HealthyRun)
        {
            Failures = 0;
            return FirstDelay;
        }

        if (!IsOpen) Failures++;
        if (IsOpen) return null;
        var delay = FirstDelay * Math.Pow(2, Failures - 1);
        return delay < MaxDelay ? delay : MaxDelay;
    }

    public void Reset() => Failures = 0;
}
