using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MochiDock.Core;

/// <summary>The two games a saved Riot sign-in can be assigned to.</summary>
public enum RiotGame { LeagueOfLegends, Valorant }

/// <summary>What the Riot Client's private settings file says about the signed-in account. <see cref="Subject"/> is null when signed out.</summary>
public sealed record RiotSessionInfo(string? Subject)
{
    public bool IsSignedIn => Subject != null;
}

public enum RiotSwitchAction
{
    /// <summary>The wanted account is already signed in: just start the game.</summary>
    LaunchOnly,
    /// <summary>Close the Riot Client, put the saved sign-in back, start the game.</summary>
    Swap,
    /// <summary>The signed-in account is not saved anywhere; swapping would lose its sign-in.</summary>
    RefuseUnsaved,
}

/// <summary>
/// Pure rules for switching the Riot Client's saved sign-in ("Stay signed in"). Only the account id is taken out of the file (the
/// "sub" claim of its id token, or the "sub" cookie older clients wrote); no password is ever involved.
/// </summary>
public static class RiotSessionPolicy
{
    public static string LaunchArguments(RiotGame game) =>
        $"--launch-product={(game == RiotGame.Valorant ? "valorant" : "league_of_legends")} --launch-patchline=live";

    /// <summary>A running one of these means a game is open, and the client must not be closed under it.</summary>
    public static IReadOnlyList<string> GameProcesses { get; } =
        new[] { "League of Legends", "LeagueClient", "LeagueClientUx", "VALORANT-Win64-Shipping" };

    public static IReadOnlyList<string> ClientProcesses { get; } =
        new[] { "RiotClientServices", "Riot Client", "RiotClientUx", "RiotClientUxRender", "RiotClientCrashHandler" };

    /// <summary>
    /// The current client keeps its session as tokens under psl: authorization; older ones kept cookies under riot-login. A file
    /// laid out any other way reads as signed out.
    /// </summary>
    public static RiotSessionInfo Read(string? yaml)
    {
        if (string.IsNullOrWhiteSpace(yaml)) return new RiotSessionInfo((string?)null);
        return new RiotSessionInfo(ReadTokens(yaml) ?? ReadCookies(yaml));
    }

    /// <summary>
    /// The file with every sign-in taken out and only the device id (rso-authenticator) kept, so the client opens at its login
    /// screen without the saved account having been signed out, which would cancel it.
    /// </summary>
    public static string SignedOut(string yaml)
    {
        var kept = new List<string>();
        bool keep = false;
        foreach (var line in yaml.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.Length > 0 && !char.IsWhiteSpace(line[0])) keep = line.Trim() == "rso-authenticator:";
            if (keep) kept.Add(line);
        }
        return kept.Count == 0 ? "" : string.Join('\n', kept).TrimEnd() + "\n";
    }

    // A refresh token means the session outlives the client; the id token says whose it is.
    private static string? ReadTokens(string yaml)
    {
        string? idToken = null;
        bool inPsl = false, hasRefresh = false;
        foreach (var raw in yaml.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (!char.IsWhiteSpace(line[0])) { inPsl = line.Trim() == "psl:"; continue; }
            if (!inPsl) continue;
            var text = line.Trim();
            int colon = text.IndexOf(':');
            if (colon <= 0) continue;
            string key = text[..colon], value = text[(colon + 1)..].Trim().Trim('"', '\'');
            if (key == "id_token" && value.Length > 0) idToken ??= value;
            if (key == "refresh_token" && value.Length > 0) hasRefresh = true;
        }
        return hasRefresh ? TokenSubject(idToken) : null;
    }

    private static string? TokenSubject(string? token)
    {
        var parts = token?.Split('.');
        if (parts is not { Length: 3 }) return null;
        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var doc = JsonDocument.Parse(Convert.FromBase64String(payload));
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("sub", out var sub)
                && sub.ValueKind == JsonValueKind.String && sub.GetString() is { Length: > 0 } id ? id : null;
        }
        catch (Exception ex) when (ex is FormatException or JsonException) { return null; }
    }

    private static string? ReadCookies(string yaml)
    {
        string? name = null, value = null, subject = null;
        bool hasSession = false, inLogin = false;
        int cookiesIndent = -1;

        void EndCookie()
        {
            if (!string.IsNullOrEmpty(value))
            {
                if (name == "ssid") hasSession = true;
                if (name == "sub") subject = value;
            }
            name = value = null;
        }

        foreach (var raw in yaml.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Trim().Length == 0) continue;
            int indent = line.Length - line.TrimStart().Length;
            var text = line.Trim();
            if (indent == 0) { EndCookie(); cookiesIndent = -1; inLogin = text == "riot-login:"; continue; }
            if (!inLogin) continue;
            if (cookiesIndent >= 0 && (indent < cookiesIndent || (indent == cookiesIndent && !text.StartsWith('-')))) { EndCookie(); cookiesIndent = -1; }
            if (text == "cookies:") { cookiesIndent = indent; continue; }
            if (cookiesIndent < 0) continue;
            if (text.StartsWith('-')) { EndCookie(); text = text[1..].Trim(); }
            int colon = text.IndexOf(':');
            if (colon <= 0) continue;
            string key = text[..colon], field = text[(colon + 1)..].Trim().Trim('"', '\'');
            if (key == "name") name = field;
            else if (key == "value") value = field;
        }
        EndCookie();
        return hasSession ? subject : null;
    }

    public static RiotSwitchAction Decide(RiotSessionInfo current, string targetSubject, IEnumerable<string> savedSubjects)
    {
        if (!current.IsSignedIn) return RiotSwitchAction.Swap;
        if (current.Subject == targetSubject) return RiotSwitchAction.LaunchOnly;
        foreach (var saved in savedSubjects)
            if (saved == current.Subject) return RiotSwitchAction.Swap;
        return RiotSwitchAction.RefuseUnsaved;
    }
}
