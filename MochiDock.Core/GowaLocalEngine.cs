using System.Security.Cryptography;

namespace MochiDock.Core;

/// <summary>
/// How MochiDock starts its own local GOWA engine and talks to it. Binding to 127.0.0.1 keeps other computers out, but not the web
/// pages open in a browser on this PC: GOWA has no login by default and lets every website read its answers. So each start gets a
/// new random password and webhook token, and no other website is allowed to read anything.
/// </summary>
public static class GowaLocalEngine
{
    /// <summary>The user name of the login. Only the password is a secret.</summary>
    public const string User = "mochidock";

    /// <summary>A new random secret (128 bits, hex: safe in a command line, a URL and GOWA's "user:password" format).</summary>
    public static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public static string BaseUrl(int port) => $"http://127.0.0.1:{port}";

    /// <summary>Where the engine delivers its events; MochiDock's listener refuses a call without the token.</summary>
    public static string WebhookUrl(int webhookPort, string webhookToken) => $"{BaseUrl(webhookPort)}/webhook?token={webhookToken}";

    /// <summary>The dashboard link with the login in it, so the browser does not ask for a password nobody knows.</summary>
    public static string DashboardUrl(int port, string password) => $"http://{User}:{password}@127.0.0.1:{port}/";

    /// <summary>The engine's command line. It holds secrets: never log it.</summary>
    public static string Arguments(int port, int webhookPort, string password, string webhookToken) =>
        $"rest --host=127.0.0.1 --port={port} --basic-auth={User}:{password} --cors-allowed-origins={BaseUrl(port)}"
        + $" --webhook={WebhookUrl(webhookPort, webhookToken)} --webhook-events=\"message,message.ack\" --auto-download-media=false";
}
