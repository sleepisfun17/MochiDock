using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using Xunit;

namespace MochiDock.Tests;

public class Batch5ReliabilityAccuracyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mochidock-batch5-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    // Connect starts a refresh that uses the thread pool, which can take seconds to run on a busy CI machine. A refresh
    // still running turns the next RefreshAsync into a no-op, so wait until it has finished rather than for a fixed short time.
    static async Task WaitForFirstRefreshAsync(CalendarFeedService service)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (service.IsRefreshing && DateTime.UtcNow < deadline) await Task.Delay(10);
        Assert.False(service.IsRefreshing, "the first refresh never finished");
    }

    sealed class PlainProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plain) => plain.Select(b => (byte)(b ^ 0x5A)).ToArray();
        public byte[] Unprotect(byte[] sealedBytes) => sealedBytes.Select(b => (byte)(b ^ 0x5A)).ToArray();
    }

    sealed class CalendarWindowHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public List<string?> SentEtags { get; } = new();
        private readonly string _ics;

        public CalendarWindowHandler(string ics) => _ics = ics;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            string? ifNoneMatch = request.Headers.IfNoneMatch.FirstOrDefault()?.Tag;
            SentEtags.Add(ifNoneMatch);

            if (!string.IsNullOrEmpty(ifNoneMatch))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));

            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_ics, Encoding.UTF8, "text/calendar")
            };
            resp.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
            return Task.FromResult(resp);
        }
    }

    [Fact]
    public async Task CalendarFeedRefetchesWhenDateAdvancesDespite304Etag()
    {
        Directory.CreateDirectory(_dir);
        DateTime current = new(2026, 11, 10, 9, 0, 0);
        const string ics = """
        BEGIN:VCALENDAR
        VERSION:2.0
        BEGIN:VEVENT
        UID:daily-1
        DTSTART;VALUE=DATE:20261110
        RRULE:FREQ=DAILY;COUNT=120
        SUMMARY:Daily Standup
        END:VEVENT
        END:VCALENDAR
        """;

        var handler = new CalendarWindowHandler(ics);
        using var http = new HttpClient(handler);
        using var service = new CalendarFeedService(new PlainProtector(), http, _dir, () => current);

        string err = service.Connect("https://example.com/cal.ics");
        Assert.Equal("", err);
        await WaitForFirstRefreshAsync(service);
        if (handler.Calls == 0) await service.RefreshAsync(force: true);
        Assert.Equal(1, handler.Calls);
        Assert.Null(handler.SentEtags[0]);

        // Same day: If-None-Match is sent and 304 is honored
        current = current.AddHours(2);
        await service.RefreshAsync(force: false);
        Assert.Equal(2, handler.Calls);
        Assert.Equal("\"v1\"", handler.SentEtags[1]);

        // Next day: expansion window is stale so If-None-Match is omitted
        current = current.AddDays(1);
        await service.RefreshAsync(force: false);
        Assert.Equal(3, handler.Calls);
        Assert.Null(handler.SentEtags[2]);
    }

    sealed class StallingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 0;
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    sealed class StallingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream()) });
    }

    [Fact]
    public async Task CalendarFeedAbortsStalledStreamWithinReadTimeout()
    {
        Directory.CreateDirectory(_dir);
        using var http = new HttpClient(new StallingHandler());
        using var service = new CalendarFeedService(new PlainProtector(), http, _dir, readChunkTimeout: TimeSpan.FromMilliseconds(120));

        string err = service.Connect("https://example.com/stall.ics");
        Assert.Equal("", err);
        await WaitForFirstRefreshAsync(service);
        if (service.State == CalendarFeedState.Loading) await service.RefreshAsync(force: true);
        Assert.Equal(CalendarFeedState.Offline, service.State);
    }

    [Fact]
    public async Task PhoneDropExpiresAbandonedApprovedBatch()
    {
        Directory.CreateDirectory(_dir);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var server = new PhoneDropServer(_dir, () => now, approvedIdleTimeout: TimeSpan.FromSeconds(5));
        int port;
        using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        await server.StartAsync(IPAddress.Loopback, port);
        try
        {
            string? batchId = null;
            server.ApprovalRequested += p => batchId = p.Id;

            using var client = new HttpClient();
            string token = server.Url.Split('#')[1];
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var reqRes = await client.PostAsync($"http://127.0.0.1:{port}/requests",
                new StringContent("""[{"name":"a.txt","size":10}]""", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.Accepted, reqRes.StatusCode);
            Assert.NotNull(batchId);
            Assert.True(server.Answer(batchId!, approve: true));

            // Advance past approvedIdleTimeout without uploading
            now = now.AddSeconds(10);

            // A new request should now succeed because the abandoned approved batch expired
            var reqRes2 = await client.PostAsync($"http://127.0.0.1:{port}/requests",
                new StringContent("""[{"name":"b.txt","size":10}]""", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.Accepted, reqRes2.StatusCode);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public void GowaServiceStartAndStopSerializeWithoutExceptions()
    {
        var gowa = new GowaService();
        gowa.ConfigureFromSettings(new AppSettings { EnableWhatsApp = false });
        Parallel.For(0, 10, i =>
        {
            if (i % 2 == 0) gowa.Start();
            else gowa.Stop();
        });
        gowa.Stop();
    }

    [Fact]
    public void PomodoroClockTracksWallClockDeadlineAcrossDelaysAndPauseResume()
    {
        DateTimeOffset now = new(2026, 11, 10, 10, 0, 0, TimeSpan.Zero);
        var clock = new PomodoroClock(() => now);
        clock.StartWork(25);

        now = now.AddMinutes(10);
        Assert.Null(clock.Tick());
        Assert.Equal(TimeSpan.FromMinutes(15), clock.RemainingTime);

        Assert.True(clock.Pause());
        now = now.AddMinutes(30); // paused time must not elapse
        Assert.Equal(TimeSpan.FromMinutes(15), clock.RemainingTime);

        Assert.True(clock.Resume());
        now = now.AddMinutes(15);
        Assert.Equal(PomodoroPhase.Working, clock.Tick());
        Assert.Equal(PomodoroPhase.Stopped, clock.State);
    }

    [Fact]
    public void ScriptReaderComputeScrollStepMatchesReadingDuration()
    {
        // 150 words at 150 WPM = 60 seconds; 600 DIPs scrollable height => 10 DIPs/sec
        double step = ScriptReaderEngine.ComputeScrollStep(600, 150, 150, 0.5);
        Assert.Equal(5.0, step, 3);
    }

    [Fact]
    public void Fx24hDeltaRejectsStaleGapsAndIgnoresMultiDayChartPreviousClose()
    {
        var now = DateTimeOffset.Parse("2026-11-10T12:00:00Z");
        var sparseBars = new (DateTimeOffset At, decimal Value)[]
        {
            (now.AddHours(-36), 100m),
            (now.AddHours(-1), 110m)
        };
        // Closest bar to -24h is 12h away (> 6h default maxGap) -> null
        Assert.Null(FxMath.Calculate24hDelta(110m, sparseBars, now));

        // Multi-day ChangePercent (e.g. 1M chartPreviousClose = +25%) must not be reported as 24h delta
        var markets = new Dictionary<string, MarketQuote>
        {
            ["USD/JPY"] = new("USD/JPY", "Yahoo Finance", 150m, now, now, [], "1h", 120m, 25m),
            ["USD/JPY:7D"] = new("USD/JPY", "Yahoo Finance", 150m, now, now,
                [new(now.AddHours(-24), 148m), new(now.AddHours(-1), 150m)], "1h", 120m, 25m)
        };
        var delta = FxRatesService.Delta24h(150m, "USD/JPY", markets);
        Assert.NotNull(delta);
        Assert.True(Math.Abs(delta!.Value - 1.35135m) < 0.01m);
    }
}
