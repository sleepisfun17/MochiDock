using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

/// <summary>Local WhatsApp mode against web pages open on the same PC: they can reach 127.0.0.1 but must get nothing from it.</summary>
public class GowaLocalSecurityTests
{
    static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    static GowaService Local(int port, int webhookPort)
    {
        var service = new GowaService();
        service.ConfigureFromSettings(new AppSettings { EnableWhatsApp = true, GowaMode = "Local", GowaPort = port, WebhookPort = webhookPort, RemoteWebhookToken = "remote-token" });
        return service;
    }

    static string Password(GowaService service) => new Uri(service.DashboardUrl).UserInfo.Split(':')[1];

    [Fact]
    public void TheEngineStartsWithALoginAndNoOtherWebsiteAllowed()
    {
        string args = GowaLocalEngine.Arguments(3099, 47823, "pass", "token");
        Assert.Contains(" --host=127.0.0.1 ", args);
        Assert.Contains(" --basic-auth=mochidock:pass ", args);
        Assert.Contains(" --cors-allowed-origins=http://127.0.0.1:3099 ", args);   // empty would mean every website
        Assert.Contains(" --webhook=http://127.0.0.1:47823/webhook?token=token ", args);
        Assert.Contains("--webhook-events=\"message,message.ack\"", args);
    }

    [Fact]
    public void SecretsAreLongRandomAndSafeInACommandLine()
    {
        var secrets = Enumerable.Range(0, 50).Select(_ => GowaLocalEngine.NewSecret()).ToList();
        Assert.Equal(50, secrets.Distinct().Count());
        Assert.All(secrets, s => { Assert.Equal(32, s.Length); Assert.All(s, c => Assert.True(char.IsAsciiHexDigitLower(c))); });
    }

    [Fact]
    public async Task RequestsAndTheDashboardLinkUseTheEnginesPassword()
    {
        int port = FreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var service = Local(port, FreePort());
        var check = service.CheckConnectionAsync();
        var context = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10));
        string? sent = context.Request.Headers["Authorization"];
        context.Response.OutputStream.Write("""{"results":[{"id":"a","display_name":"Phone","jid":"6281@s.whatsapp.net","state":"logged_in"}]}"""u8);
        context.Response.Close();

        Assert.True(await check);
        string login = "mochidock:" + Password(service);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(login)), sent);
        Assert.Contains($"--basic-auth={login} ", service.LocalEngineArguments);
        Assert.Equal($"http://{login}@127.0.0.1:{port}/", service.DashboardUrl);
        Assert.False(service.RemoteCredentialsChanged);   // the local password must not look like a changed server login, which restarts the engine
    }

    [Fact]
    public void TheDashboardLinkOfASharedServerHasNoLoginInIt()
    {
        var service = new GowaService();
        service.ConfigureFromSettings(new AppSettings { EnableWhatsApp = true, GowaMode = "Remote", RemoteGowaUrl = "http://127.0.0.1:1", RemoteWebhookToken = "t" });
        Assert.Equal("http://127.0.0.1:1/", service.DashboardUrl);
    }

    [Fact]
    public async Task OnlyTheEngineCanReportAMessage()
    {
        // No engine exists in the test data folder, so Start only opens the webhook listener.
        var service = Local(FreePort(), FreePort());
        string before = Password(service);
        var received = new List<string>();
        service.MessageReceived += n => { lock (received) received.Add(n.Message); };
        service.Start();
        try
        {
            Assert.NotEqual(before, Password(service));   // every start has its own password
            using var http = new HttpClient();
            string url = service.LocalWebhookUrl, bare = url[..url.IndexOf('?')];

            Assert.Equal(HttpStatusCode.Unauthorized, await Post(http, bare, "forged-1"));
            Assert.Equal(HttpStatusCode.Unauthorized, await Post(http, bare + "?token=wrong", "forged-2"));
            Assert.Equal(HttpStatusCode.Unauthorized, await Post(http, bare + "?token=remote-token", "forged-3"));   // the shared server's token is another one
            Assert.Equal(3, service.RejectedWebhookCount);
            Assert.Equal(HttpStatusCode.OK, await Post(http, url, "real"));
            Assert.Equal(new[] { "real" }, received);

            service.Start();
            Assert.Equal(HttpStatusCode.Unauthorized, await Post(http, url, "old token"));   // and its own token
        }
        finally { service.Stop(); }
    }

    static async Task<HttpStatusCode> Post(HttpClient http, string url, string text)
    {
        string body = $$"""{"event":"message","device_id":"a","payload":{"id":"{{text}}","from":"628123@s.whatsapp.net","chat_id":"628123@s.whatsapp.net","body":"{{text}}","timestamp":"{{DateTime.UtcNow:O}}"} }""";
        // text/plain: what a web page can send to another address without asking first.
        using var response = await http.PostAsync(url, new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("text/plain")));
        return response.StatusCode;
    }
}
