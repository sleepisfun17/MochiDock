namespace MochiDock.Core;

/// <summary>A ping that got an answer: how long it took and which host answered.</summary>
public readonly record struct PingAnswer(long Milliseconds, string Host);

/// <summary>
/// The hosts the connection is probed with: the one the person chose first, then backups, so one blocked or busy host
/// does not look like a lost connection.
/// </summary>
public static class PingHosts
{
    public const string DefaultPrimary = "1.1.1.1";
    public const string DefaultBackups = "8.8.8.8, 9.9.9.9";
    public const int MaxBackups = 4;

    /// <summary>The valid hosts in <paramref name="text"/> (separated by commas, semicolons or spaces), without repeats, at most <see cref="MaxBackups"/>.</summary>
    public static IReadOnlyList<string> Parse(string? text) => Parse(text, out _);

    /// <summary>Same, and the entries that were not an IP address or host name.</summary>
    public static IReadOnlyList<string> Parse(string? text, out IReadOnlyList<string> rejected)
    {
        var good = new List<string>();
        var bad = new List<string>();
        foreach (var part in (text ?? "").Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!SettingsValidation.TryNormalizePingHost(part, out string host)) bad.Add(part);
            else if (!good.Contains(host, StringComparer.OrdinalIgnoreCase) && good.Count < MaxBackups) good.Add(host);
        }
        rejected = bad;
        return good;
    }

    /// <summary>The list to probe: the main host (the default when it is not valid), then the backups that differ from it.</summary>
    public static IReadOnlyList<string> Build(string? primary, string? backups)
    {
        string first = SettingsValidation.TryNormalizePingHost(primary, out string host) ? host : DefaultPrimary;
        var list = new List<string> { first };
        foreach (var backup in Parse(backups))
            if (!list.Contains(backup, StringComparer.OrdinalIgnoreCase)) list.Add(backup);
        return list;
    }

    /// <summary>
    /// Pings the first host; when it gets no answer, pings all the others at once and takes the first answer. Null only when every
    /// host failed, which is what a lost connection looks like. <paramref name="pingOne"/> returns the round trip in ms, or -1.
    /// </summary>
    public static async Task<PingAnswer?> FirstAnswerAsync(IReadOnlyList<string> hosts, Func<string, Task<long>> pingOne)
    {
        if (hosts.Count == 0) return null;
        long first = await pingOne(hosts[0]).ConfigureAwait(false);
        if (first >= 0) return new PingAnswer(first, hosts[0]);

        var pending = hosts.Skip(1).Select(async h => (Host: h, Ms: await pingOne(h).ConfigureAwait(false))).ToList();
        while (pending.Count > 0)
        {
            var done = await Task.WhenAny(pending).ConfigureAwait(false);
            pending.Remove(done);
            var (host, ms) = await done.ConfigureAwait(false);
            if (ms >= 0) return new PingAnswer(ms, host);
        }
        return null;
    }
}
