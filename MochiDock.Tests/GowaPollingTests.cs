using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MochiDock.Services;

/// <summary>Runs the WhatsApp poll (the only source of new messages in Remote mode) against a local stand-in server.</summary>
public sealed class GowaPollingTests : IDisposable
{
    sealed record Message(string Chat, int Number, DateTime At);

    readonly HttpListener _listener = new();
    readonly GowaService _service;
    readonly List<string> _got = new();
    readonly List<Message> _messages = new();
    readonly HashSet<string> _failing = new();
    // Messages older than the service start are ignored, so the test's clock starts just after it.
    readonly DateTime _start = DateTime.UtcNow.AddSeconds(5);

    public GowaPollingTests()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        string url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
        probe.Stop();
        _listener.Prefixes.Add(url + "/");
        _listener.Start();
        _ = Task.Run(Serve);
        _service = new GowaService { UseRemoteServer = true, RemoteServerUrl = url };
        _service.MessageReceived += m => { lock (_got) _got.Add(m.FromJid.Split('@')[0] + ":" + m.Message); };
    }

    public void Dispose() { try { _listener.Close(); } catch { } }

    async Task Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); } catch { return; }
            string path = context.Request.Url!.AbsolutePath;
            int limit = int.Parse(context.Request.QueryString["limit"]!);
            object[] data;
            lock (_messages)
            {
                if (path == "/chats")
                    data = _messages.GroupBy(m => m.Chat).Select(g => (g.Key, Last: g.Max(m => m.At))).OrderByDescending(c => c.Last).Take(limit)
                        .Select(c => (object)new { jid = c.Key, name = "Chat", last_message_time = c.Last.ToString("O") }).ToArray();
                else
                {
                    string chat = Uri.UnescapeDataString(path.Split('/')[2]);
                    if (_failing.Contains(chat)) { context.Response.StatusCode = 500; context.Response.Close(); continue; }
                    data = _messages.Where(m => m.Chat == chat).OrderByDescending(m => m.At).Take(limit)
                        .Select(m => (object)new { id = m.Chat + m.Number, content = m.Number.ToString(), sender = m.Chat, timestamp = m.At.ToString("O"), is_from_me = false }).ToArray();
                }
            }
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { results = new { data } }));
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    void Send(string chat, int number, int second) { lock (_messages) _messages.Add(new Message(chat + "@s.whatsapp.net", number, _start.AddSeconds(second))); }
    Task Poll() => _service.PollAccountAsync("dev", CancellationToken.None);

    [Fact]
    public async Task AFailedReadIsTriedAgainAndLosesNothing()
    {
        Send("a", 0, 0); Send("b", 0, 0);
        await Poll();
        Send("a", 1, 1); Send("b", 1, 2);
        lock (_messages) _failing.Add("a@s.whatsapp.net");
        await Poll();
        Assert.Equal(["b:1"], _got);

        Send("a", 2, 3);
        await Poll();
        lock (_messages) _failing.Clear();
        await Poll();
        await Poll();
        Assert.Equal(["b:1", "a:1", "a:2"], _got);
    }

    [Fact]
    public async Task ABurstInOneChatIsDeliveredInFullAndInOrder()
    {
        Send("a", 0, 0);
        await Poll();
        for (int i = 1; i <= 9; i++) Send("a", i, i);
        await Poll();
        await Poll();
        Assert.Equal(Enumerable.Range(1, 9).Select(i => "a:" + i), _got);
    }

    [Fact]
    public async Task ManyChatsAtOnceAreAllRead()
    {
        Send("seed", 0, 0);
        await Poll();
        for (int i = 1; i <= 20; i++) Send("c" + i, 1, i);
        await Poll();
        Assert.Equal(20, _got.Count);
    }
}
