using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Tests;

public sealed class PhoneDropTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AuraDrop-" + Guid.NewGuid().ToString("N"));
    private PhoneDropServer _server = null!;
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(10) };
    private DateTimeOffset _clock = DateTimeOffset.UtcNow;
    private int _port;
    public async Task InitializeAsync()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        _port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        _server = new PhoneDropServer(_root, () => _clock, TimeSpan.FromSeconds(60));
        await _server.StartAsync(IPAddress.Loopback, _port);
        _client.BaseAddress = new Uri($"http://127.0.0.1:{_port}/");
        SetToken();
    }
    private void SetToken() => _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new Uri(_server.Url).Fragment.TrimStart('#'));
    private async Task<string> Propose(params DropFile[] files)
    {
        using var content = new StringContent(JsonSerializer.Serialize(files), System.Text.Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync("requests", content);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }
    [Fact] public async Task UnauthorizedRequestCannotProposeOrUpload()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        using var proposal = await _client.PostAsJsonAsync("requests", new[] { new DropFile("a.txt",1) });
        using var upload = await _client.PostAsync("uploads/no/0",new ByteArrayContent(new byte[1]));
        Assert.Equal(HttpStatusCode.Forbidden,proposal.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,upload.StatusCode);
        Assert.Empty(Directory.GetFiles(_root));
    }
    [Fact] public async Task PendingAndRejectedRequestsCannotWrite()
    {
        string id = await Propose(new DropFile("a.txt",1));
        using var pending = await _client.PostAsync($"uploads/{id}/0",new ByteArrayContent(new byte[1]));
        Assert.Equal(HttpStatusCode.Conflict,pending.StatusCode);
        Assert.True(_server.Answer(id,false));
        using var rejected = await _client.PostAsync($"uploads/{id}/0",new ByteArrayContent(new byte[1]));
        Assert.Equal(HttpStatusCode.Conflict,rejected.StatusCode);
        Assert.Empty(Directory.GetFiles(_root));
    }
    [Fact] public async Task ApprovalExpiresAndCannotBeAcceptedLate()
    {
        string id = await Propose(new DropFile("a.txt",1)); _clock += TimeSpan.FromSeconds(61);
        Assert.False(_server.Answer(id,true));
        using var status = await _client.GetAsync("requests/"+id);
        var json = await status.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("expired",json.GetProperty("state").GetString());
    }
    [Fact] public async Task ApprovedUploadsNeverOverwriteOrEscape()
    {
        File.WriteAllText(Path.Combine(_root,"a.txt"),"original");
        string id = await Propose(new DropFile("../../a.txt",3)); Assert.True(_server.Answer(id,true));
        using var response = await _client.PostAsync($"uploads/{id}/0",new ByteArrayContent(new byte[]{1,2,3}));
        response.EnsureSuccessStatusCode();
        Assert.Equal("original",File.ReadAllText(Path.Combine(_root,"a.txt")));
        Assert.Equal(new byte[]{1,2,3},File.ReadAllBytes(Path.Combine(_root,"a (1).txt")));
        Assert.Empty(Directory.GetFiles(_root,".partial-*"));
        using var replay = await _client.PostAsync($"uploads/{id}/0",new ByteArrayContent(new byte[]{1,2,3}));
        Assert.Equal(HttpStatusCode.Conflict,replay.StatusCode);
    }
    [Fact] public async Task OversizedAndTamperedRequestsWriteNothing()
    {
        using var largeContent = new StringContent(JsonSerializer.Serialize(new[]{new DropFile("big",PhoneDropPolicy.MaxFileBytes+1)}), System.Text.Encoding.UTF8, "application/json");
        using var oversized = await _client.PostAsync("requests",largeContent);
        Assert.False(oversized.IsSuccessStatusCode);
        string id = await Propose(new DropFile("a.txt",2)); _server.Answer(id,true);
        using var tampered = await _client.PostAsync($"uploads/{id}/0",new ByteArrayContent(new byte[3]));
        Assert.Equal(HttpStatusCode.BadRequest,tampered.StatusCode);
        Assert.Empty(Directory.GetFiles(_root));
    }
    [Fact] public async Task RestartInvalidatesOldSecretAndApprovals()
    {
        string id = await Propose(new DropFile("a",1)); _server.Answer(id,true);
        await _server.StopAsync(); await _server.StartAsync(IPAddress.Loopback,_port);
        using var oldToken = await _client.GetAsync("requests/"+id);
        Assert.Equal(HttpStatusCode.Forbidden,oldToken.StatusCode);
        SetToken(); using var oldApproval = await _client.PostAsync($"uploads/{id}/0",new ByteArrayContent(new byte[1]));
        Assert.Equal(HttpStatusCode.Conflict,oldApproval.StatusCode);
    }
    [Fact] public async Task InactiveSessionIsRejected()
    {
        _clock += TimeSpan.FromMinutes(16);
        using var response = await _client.PostAsJsonAsync("requests",new[]{new DropFile("a",1)});
        Assert.Equal(HttpStatusCode.Forbidden,response.StatusCode);
    }
    private sealed class PausedContent : HttpContent
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override bool TryComputeLength(out long length) { length=5;return true; }
        protected override Task SerializeToStreamAsync(Stream stream,TransportContext? context) => SerializeToStreamAsync(stream,context,CancellationToken.None);
        protected override async Task SerializeToStreamAsync(Stream stream,TransportContext? context,CancellationToken token)
        { await stream.WriteAsync(new byte[]{1},token);await stream.FlushAsync(token);Started.TrySetResult();await Task.Delay(Timeout.Infinite,token); }
    }
    [Fact] public async Task StopCancelsPartialUploadAndCleansStaging()
    {
        string id = await Propose(new DropFile("partial.bin",5)); _server.Answer(id,true);
        using var content = new PausedContent(); using var cancellation = new CancellationTokenSource();
        var receiving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.Changed += () => { if (_server.Status.StartsWith("Receiving")) receiving.TrySetResult(); };
        Task<HttpResponseMessage> sending = _client.PostAsync($"uploads/{id}/0",content,cancellation.Token);
        try
        {
            await content.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (Directory.GetFiles(_root,".partial-*").Length == 0) await Task.Delay(10,deadline.Token);
            await _server.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Empty(Directory.GetFiles(_root));
        }
        finally { cancellation.Cancel(); try { using var ignored = await sending; } catch { } }
    }
    [Theory] [InlineData("../../CON.txt","_CON.txt")] [InlineData("C:\\temp\\a?.txt","a_.txt")] [InlineData("..","upload")] [InlineData("x.exe.","x.exe")]
    public void WindowsNamesAreSafe(string original,string expected) => Assert.Equal(expected,PhoneDropPolicy.SafeName(original));
    [Fact] public void BatchLimitsAreEnforced()
    {
        Assert.Throws<ArgumentException>(()=>PhoneDropPolicy.Validate(Enumerable.Repeat(new DropFile("x",1),11).ToArray()));
        Assert.Throws<ArgumentException>(()=>PhoneDropPolicy.Validate(Enumerable.Repeat(new DropFile("x",PhoneDropPolicy.MaxFileBytes),3).ToArray()));
        Assert.Throws<ArgumentException>(()=>PhoneDropPolicy.Validate(new[]{new DropFile("x",-1)}));
    }
    [Fact] public async Task ChunkedProposalIsRejectedBeforeApproval()
    {
        using var content = JsonContent.Create(new[]{new DropFile("a",1)});
        using var response = await _client.PostAsync("requests",content);
        Assert.Equal(HttpStatusCode.LengthRequired,response.StatusCode);
        Assert.False(_server.HasPendingApproval);
        Assert.Empty(Directory.GetFiles(_root));
    }
    private async Task WaitForPartials(int count)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (Directory.GetFiles(_root,".partial-*").Length != count) await Task.Delay(10,deadline.Token);
    }
    [Fact] public async Task ThirdConcurrentUploadIsRejected()
    {
        string id = await Propose(new DropFile("one",5),new DropFile("two",5),new DropFile("three",5));
        _server.Answer(id,true);
        using var first = new PausedContent(); using var second = new PausedContent(); using var cancellation = new CancellationTokenSource();
        var sendingFirst = _client.PostAsync($"uploads/{id}/0",first,cancellation.Token);
        var sendingSecond = _client.PostAsync($"uploads/{id}/1",second,cancellation.Token);
        try
        {
            await WaitForPartials(2);
            using var third = await _client.PostAsync($"uploads/{id}/2",new ByteArrayContent(new byte[5]));
            Assert.Equal((HttpStatusCode)429,third.StatusCode);
            await _server.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Empty(Directory.GetFiles(_root));
        }
        finally
        {
            cancellation.Cancel();
            try { using var ignored = await sendingFirst; } catch { }
            try { using var ignored = await sendingSecond; } catch { }
        }
    }
    [Fact] public async Task IdleUploadTimeoutRemovesPartialFile()
    {
        await _server.StopAsync();
        _server = new PhoneDropServer(_root,()=>_clock,TimeSpan.FromMilliseconds(250));
        await _server.StartAsync(IPAddress.Loopback,_port); SetToken();
        string id = await Propose(new DropFile("idle",5)); _server.Answer(id,true);
        using var content = new PausedContent(); using var cancellation = new CancellationTokenSource();
        var sending = _client.PostAsync($"uploads/{id}/0",content,cancellation.Token);
        try
        {
            await WaitForPartials(1);
            await WaitForPartials(0);
            Assert.Empty(Directory.GetFiles(_root));
        }
        finally { cancellation.Cancel();try { using var ignored = await sending; } catch { } }
    }
    [Fact] public async Task StopTimeoutStillCleansUpAndAllowsCleanRestart()
    {
        await _server.StopAsync();
        _server = new PhoneDropServer(_root, () => _clock, TimeSpan.FromSeconds(60), stopDrainTimeout: TimeSpan.FromMilliseconds(120));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.WriteResponseOverride = async (_, _, _) => await release.Task;
        await _server.StartAsync(IPAddress.Loopback, _port); SetToken();

        var stalledGet = _client.GetAsync("/");
        await Task.Delay(50);
        await _server.StopAsync();

        Assert.False(_server.IsRunning);
        Assert.Equal("Phone drop stopped", _server.Status);

        _server.WriteResponseOverride = null;
        await _server.StartAsync(IPAddress.Loopback, _port);
        Assert.True(_server.IsRunning);

        release.TrySetResult();
        try { using var ignored = await stalledGet; } catch { }
    }
    [Fact] public async Task ResponseWriteFailureAfterCommitKeepsBatchCompleted()
    {
        string id = await Propose(new DropFile("note.txt", 4));
        _server.Answer(id, true);

        _server.WriteResponseOverride = (response, bytes, token) =>
        {
            if (response.StatusCode == 200 && System.Text.Encoding.UTF8.GetString(bytes).Contains("success", StringComparison.Ordinal))
                throw new IOException("Simulated client disconnect during ack");
            return response.OutputStream.WriteAsync(bytes, token).AsTask();
        };

        try
        {
            using var upload = await _client.PostAsync($"uploads/{id}/0", new ByteArrayContent("hola"u8.ToArray()));
        }
        catch { }
        finally { _server.WriteResponseOverride = null; }

        Assert.True(File.Exists(Path.Combine(_root, "note.txt")));
        var status = await _client.GetFromJsonAsync<JsonElement>($"requests/{id}");
        Assert.Equal("completed", status.GetProperty("state").GetString());
    }
    // ---- Files from the PC to the phone ----
    private string Offer(string name, byte[] content, string id = "file1")
    {
        string folder = Path.Combine(_root, "mine"); Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name); File.WriteAllBytes(path, content);
        _server.SetShared([new SharedFile(id, path)]);
        return path;
    }
    private async Task<string> Ticket(string id = "file1")
    {
        using var response = await _client.PostAsync($"files/{id}/ticket", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString()!;
    }
    // A download link is followed by the browser, which does not send the secret.
    private async Task<HttpResponseMessage> Follow(string path, HttpCompletionOption option = HttpCompletionOption.ResponseContentRead)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var browser = new HttpClient { BaseAddress = _client.BaseAddress, Timeout = TimeSpan.FromSeconds(10) };
        return await browser.SendAsync(request, option);
    }
    [Fact] public async Task AnOfferedFileIsListedAndDownloaded()
    {
        byte[] content = System.Security.Cryptography.RandomNumberGenerator.GetBytes(300_000);
        string path = Offer("請求書 100%.pdf", content);
        string body = await _client.GetStringAsync("files");
        var file = JsonDocument.Parse(body).RootElement.GetProperty("files")[0];
        Assert.Equal(("file1", "請求書 100%.pdf", 300_000), (file.GetProperty("id").GetString(), file.GetProperty("name").GetString(), file.GetProperty("size").GetInt32()));
        Assert.DoesNotContain("mine", body);   // never where it is on this PC
        string link = await Ticket();
        for (int i = 0; i < 2; i++)            // a phone may ask again when the user confirms
        {
            using var response = await Follow(link);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(content, await response.Content.ReadAsByteArrayAsync());
            Assert.Equal("application/octet-stream", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
            Assert.Equal("請求書 100%.pdf", response.Content.Headers.ContentDisposition.FileNameStar);
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        }
        Assert.True(File.Exists(path));
    }
    [Fact] public async Task DownloadsNeedTheSecretAndAnOfferedFile()
    {
        Offer("a.txt", [1, 2, 3]);
        File.WriteAllText(Path.Combine(_root, "private.txt"), "no");
        foreach (string id in new[] { "other", "..%2Fprivate.txt", "private.txt" })
        {
            using var unknown = await _client.PostAsync($"files/{id}/ticket", null);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }
        foreach (string path in new[] { "get/file1", "get/a.txt", "get/", "get/" + new string('A', 64) })
        {
            using var guess = await Follow(path);
            Assert.False(guess.IsSuccessStatusCode, path);
        }
        _client.DefaultRequestHeaders.Authorization = null;
        using var list = await _client.GetAsync("files");
        using var ticket = await _client.PostAsync("files/file1/ticket", null);
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (list.StatusCode, ticket.StatusCode));
    }
    [Fact] public async Task ALinkEndsWithTimeWithdrawalAndTheSession()
    {
        Offer("a.txt", [1, 2, 3]);
        string late = await Ticket(); _clock += TimeSpan.FromMinutes(3);
        using (var r = await Follow(late)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);

        string withdrawn = await Ticket(); _server.SetShared([]);
        using (var r = await Follow(withdrawn)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        string path = Offer("a.txt", [1, 2, 3]);   // offered again: the old link stays dead
        using (var r = await Follow(withdrawn)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);

        string old = await Ticket();
        await _server.StopAsync(); await _server.StartAsync(IPAddress.Loopback, _port); SetToken();
        using (var r = await Follow(old)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);

        File.Delete(path);
        Assert.Equal(0, (await _client.GetFromJsonAsync<JsonElement>("files")).GetProperty("files").GetArrayLength());
        using var gone = await _client.PostAsync("files/file1/ticket", null);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }
    [Fact] public async Task TakingAFileBackStopsItsDownload()
    {
        Offer("big.bin", new byte[60_000_000]);
        using var response = await Follow(await Ticket(), HttpCompletionOption.ResponseHeadersRead);
        await using var body = await response.Content.ReadAsStreamAsync();
        byte[] buffer = new byte[65536];
        Assert.True(await body.ReadAsync(buffer) > 0);
        _server.SetShared([]);
        await Assert.ThrowsAnyAsync<Exception>(async () => { while (await body.ReadAsync(buffer) > 0) { } });
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (_server.Status != "Not sent completely: big.bin") await Task.Delay(10, deadline.Token);
        Assert.True(_server.IsRunning);
    }
    [Fact] public async Task StoppingEndsADownloadAndAPhoneThatWentAwayFreesItsPlace()
    {
        await _server.StopAsync();
        _server = new PhoneDropServer(_root, () => _clock, TimeSpan.FromMilliseconds(400));
        await _server.StartAsync(IPAddress.Loopback, _port); SetToken();
        Offer("big.bin", new byte[60_000_000]);
        string link = await Ticket();
        using (var first = await Follow(link, HttpCompletionOption.ResponseHeadersRead))
        using (var second = await Follow(link, HttpCompletionOption.ResponseHeadersRead))
        {
            using var third = await Follow(link);
            Assert.Equal((HttpStatusCode)429, third.StatusCode);
            using var refused = await _client.PostAsync("files/file1/ticket", null);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            // Nobody reads the two bodies: the idle limit ends both.
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (true)
            {
                using var free = await _client.PostAsync("files/file1/ticket", null);
                if (free.IsSuccessStatusCode) break;
                await Task.Delay(50, deadline.Token);
            }
        }
        using var running = await Follow(await Ticket(), HttpCompletionOption.ResponseHeadersRead);
        await _server.StopAsync().WaitAsync(TimeSpan.FromSeconds(8));
        await Assert.ThrowsAnyAsync<Exception>(() => running.Content.ReadAsByteArrayAsync());
        File.Delete(Path.Combine(_root, "mine", "big.bin"));   // no longer in use
    }
    // ---- Text ----

    private async Task<HttpResponseMessage> PostText(object value) =>
        await _client.PostAsync("text", new StringContent(JsonSerializer.Serialize(value), System.Text.Encoding.UTF8, "application/json"));

    [Fact] public async Task TextFromThePhoneReachesTheClipboardAndTheResult()
    {
        string? received = null; bool works = true;
        _server.TextReceived = text => { received = text; return Task.FromResult(works); };
        using var sent = await PostText(" https://example.test/a?b=1\nsecond \"line\" \u0000");
        sent.EnsureSuccessStatusCode();
        Assert.Equal("https://example.test/a?b=1\r\nsecond \"line\"", received);
        works = false;   // another program holds the clipboard: the phone is told
        using var busy = await PostText("again");
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        Assert.Empty(Directory.GetFiles(_root));
    }
    [Fact] public async Task TextNeedsTheSecretAndHasALimit()
    {
        int received = 0;
        _server.TextReceived = _ => { received++; return Task.FromResult(true); };
        using var empty = await PostText("  ");
        using var unreadable = await PostText(new { a = 1 });
        using var tooLong = await PostText(new string('x', PhoneDropPolicy.MaxTextLength + 1));
        using var huge = await PostText(new string('x', PhoneDropPolicy.MaxTextRequestBytes));
        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge],
            new[] { empty, unreadable, tooLong, huge }.Select(r => r.StatusCode));
        _client.DefaultRequestHeaders.Authorization = null;
        using var stranger = await PostText("hello");
        Assert.Equal(HttpStatusCode.Forbidden, stranger.StatusCode);
        Assert.Equal(0, received);
    }
    [Fact] public async Task OnlyOfferedTextIsListedUntilItIsTakenBackOrTheSessionEnds()
    {
        async Task<string[]> Listed() => (await _client.GetFromJsonAsync<JsonElement>("files")).GetProperty("texts").EnumerateArray().Select(t => t.GetString()!).ToArray();
        Assert.Empty(await Listed());
        _server.SetSharedTexts([new SharedText("1", "<b>first</b>"), new SharedText("2", "second")]);
        Assert.Equal(["<b>first</b>", "second"], await Listed());
        _server.SetSharedTexts([new SharedText("2", "second")]);
        Assert.Equal(["second"], await Listed());
        await _server.StopAsync();
        await _server.StartAsync(IPAddress.Loopback, _port); SetToken();
        Assert.Empty(await Listed());
    }
    [Fact] public async Task AnEmptyFileIsSentToo()
    {
        Offer("empty.txt", []);
        using var response = await Follow(await Ticket());
        Assert.Equal((HttpStatusCode.OK, 0), (response.StatusCode, (await response.Content.ReadAsByteArrayAsync()).Length));
        Assert.Equal("Sent to the phone: empty.txt", _server.Status);
    }
    [Theory]
    [InlineData("a.txt", "attachment; filename=\"a.txt\"; filename*=UTF-8''a.txt")]
    [InlineData("a\"\r\nX: 1.txt", "attachment; filename=\"a___X: 1.txt\"; filename*=UTF-8''a%22%0D%0AX%3A%201.txt")]
    [InlineData("é'%.txt", "attachment; filename=\"_'_.txt\"; filename*=UTF-8''%C3%A9%27%25.txt")]
    public void TheFileNameCannotBreakTheHeader(string name, string header) => Assert.Equal(header, PhoneDropPolicy.ContentDisposition(name));
    [Fact] public async Task ThePageLoadsWithoutTheSecretAndOnlyFromThisPc()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        foreach (var (path, type) in new[] { ("", "text/html"), ("page.css", "text/css"), ("page.js", "text/javascript") })
        {
            using var response = await _client.GetAsync("/" + path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(type, response.Content.Headers.ContentType!.MediaType);
            Assert.Contains("default-src 'none'", string.Join(";", response.Headers.GetValues("Content-Security-Policy")));
            string body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("https://", body);
        }
        using var missing = await _client.GetAsync("/theme.css");
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);   // the page has the Default colors until it gets a look
        _server.Look = new("v2", new Dictionary<string, PhoneDropAsset> { ["theme.css"] = new("text/css", [1, 2]) });
        Assert.Equal(new byte[] { 1, 2 }, await _client.GetByteArrayAsync("/theme.css"));
        SetToken();
        Assert.Equal("v2", (await _client.GetFromJsonAsync<JsonElement>("files")).GetProperty("look").GetString());
    }
    [Fact] public async Task AnOpenPageDoesNotKeepTheSessionAlive()
    {
        _clock += TimeSpan.FromMinutes(10);
        using (var quiet = await _client.GetAsync("files?quiet=1")) Assert.Equal(HttpStatusCode.OK, quiet.StatusCode);
        _clock += TimeSpan.FromMinutes(6);
        // Refused, or closed already by the check that runs every two seconds.
        try { using var late = await _client.GetAsync("files?quiet=1"); Assert.Equal(HttpStatusCode.Forbidden, late.StatusCode); }
        catch (HttpRequestException) { Assert.False(_server.IsRunning); }
    }
    [Theory, InlineData(false), InlineData(true)] public async Task ACancelledRequestCannotBeApprovedOrUploadedAndMakesRoom(bool approved)
    {
        string id = await Propose(new DropFile("a.txt", 1));
        if (approved) Assert.True(_server.Answer(id, true));
        using (var cancel = await _client.PostAsync($"requests/{id}/cancel", null)) cancel.EnsureSuccessStatusCode();
        Assert.False(_server.HasPendingApproval);
        Assert.False(_server.Answer(id, true));
        using var upload = await _client.PostAsync($"uploads/{id}/0", new ByteArrayContent(new byte[1]));
        Assert.Equal(HttpStatusCode.Conflict, upload.StatusCode);
        Assert.Empty(Directory.GetFiles(_root));
        Assert.NotEqual(id, await Propose(new DropFile("b.txt", 1)));
    }
    public async Task DisposeAsync() { await _server.StopAsync();_client.Dispose();if(Directory.Exists(_root))Directory.Delete(_root,true); }
}
