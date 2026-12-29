using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Tests;

public class DashboardProtocolTests
{
    static DashboardState Sample(string? thumb = "AAAA") => new(
        new DashboardMedia(true, "Song \"one\"\nlive", "Artist", "Album", 12.3, 200, thumb),
        new DashboardSystem(12.5, null, 7.9, 31.8, 40, false),
        new DashboardStatus("Media", 2, "Song one"));

    [Fact]
    public void StateIsOneCamelCaseLineWithTheContractFields()
    {
        string line = DashboardProtocol.Serialize(Sample());
        Assert.DoesNotContain('\n', line);
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        Assert.Equal("state", root.GetProperty("type").GetString());
        var media = root.GetProperty("media");
        foreach (var name in new[] { "isPlaying", "title", "artist", "album", "positionSec", "durationSec", "thumbnailBase64" })
            Assert.True(media.TryGetProperty(name, out _), name);
        Assert.Equal("Song \"one\"\nlive", media.GetProperty("title").GetString());
        var system = root.GetProperty("system");
        foreach (var name in new[] { "cpuPercent", "gpuPercent", "ramUsedGb", "ramTotalGb", "volumePercent", "isMuted" })
            Assert.True(system.TryGetProperty(name, out _), name);
        Assert.Equal(JsonValueKind.Null, system.GetProperty("gpuPercent").ValueKind);
        var status = root.GetProperty("status");
        Assert.Equal("Media", status.GetProperty("activeMode").GetString());
        Assert.Equal(2, status.GetProperty("notificationCount").GetInt32());
        Assert.Equal("Song one", status.GetProperty("headlineText").GetString());
    }

    [Fact]
    public void EqualStatesCompareEqualSoUnchangedStateIsNotResent()
    {
        Assert.Equal(Sample(), Sample());
        Assert.NotEqual(Sample(), Sample(thumb: null));
    }

    [Theory]
    [InlineData("{\"cmd\":\"play_pause\"}", DashboardCommandKind.PlayPause)]
    [InlineData("{\"cmd\":\"next_track\"}", DashboardCommandKind.NextTrack)]
    [InlineData("{\"cmd\":\"prev_track\"}", DashboardCommandKind.PrevTrack)]
    [InlineData("{\"type\":\"toggle_mute\"}", DashboardCommandKind.ToggleMute)]
    [InlineData("{\"cmd\":\"PLAY_PAUSE\"}", DashboardCommandKind.PlayPause)]
    public void ParsesSimpleCommands(string line, DashboardCommandKind kind)
    {
        Assert.True(DashboardProtocol.TryParseCommand(line, out var command, out _));
        Assert.Equal(kind, command!.Kind);
    }

    [Theory]
    [InlineData("{\"cmd\":\"set_volume\",\"value\":42}", 42)]
    [InlineData("{\"cmd\":\"set_volume\",\"value\":42.6}", 43)]
    [InlineData("{\"cmd\":\"set_volume\",\"value\":\"55\"}", 55)]
    [InlineData("{\"cmd\":\"set_volume\",\"value\":150}", 100)]
    [InlineData("{\"cmd\":\"set_volume\",\"value\":-3}", 0)]
    public void SetVolumeIsClampedAndRounded(string line, int expected)
    {
        Assert.True(DashboardProtocol.TryParseCommand(line, out var command, out _));
        Assert.Equal(DashboardCommandKind.SetVolume, command!.Kind);
        Assert.Equal(expected, command.Value);
    }

    [Fact]
    public void CustomActionCarriesItsId()
    {
        Assert.True(DashboardProtocol.TryParseCommand("{\"cmd\":\"custom_action\",\"actionId\":\"show:Weather\"}", out var command, out _));
        Assert.Equal("show:Weather", command!.ActionId);
        Assert.Equal("Weather", DashboardProtocol.ShowCardTarget(command.ActionId!));
        Assert.Null(DashboardProtocol.ShowCardTarget("clear_media"));
    }

    [Fact]
    public void FxChartTargetParsesPairAndSpan()
    {
        Assert.Equal(("USD/JPY", "1M"), DashboardProtocol.FxChartTarget("fx:chart:usd/jpy:1m"));
        Assert.Equal(("", ""), DashboardProtocol.FxChartTarget("fx:chart:off"));
        Assert.Null(DashboardProtocol.FxChartTarget("fx:chart:USD/JPY:5Y"));
        Assert.Null(DashboardProtocol.FxChartTarget("fx:chart:USD/JPY"));
        Assert.Null(DashboardProtocol.FxChartTarget("show:FxRates"));
    }

    [Fact]
    public void DownsampleKeepsEndsAndLimit()
    {
        var values = Enumerable.Range(0, 500).Select(i => (double)i).ToList();
        var sampled = DashboardProtocol.Downsample(values, 96);
        Assert.Equal(96, sampled.Count);
        Assert.Equal(0, sampled[0]);
        Assert.Equal(499, sampled[^1]);
        Assert.Equal(3, DashboardProtocol.Downsample(new[] { 1.0, 2, 3 }, 96).Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"cmd\":\"format_disk\"}")]
    [InlineData("{\"value\":3}")]
    [InlineData("{\"cmd\":\"set_volume\"}")]
    [InlineData("{\"cmd\":\"set_volume\",\"value\":\"loud\"}")]
    [InlineData("{\"cmd\":\"custom_action\"}")]
    public void RejectsBadLines(string line)
    {
        Assert.False(DashboardProtocol.TryParseCommand(line, out var command, out var error));
        Assert.Null(command);
        Assert.NotEmpty(error);
    }

    [Fact]
    public void PipeIsOffByDefaultAndStaysOnThisPc()
    {
        Assert.False(new MochiDock.Models.AppSettings().EnableDashboardPipe);
        Assert.Contains("EnableDashboardPipe", SettingsTransfer.LocalOnlyKeys);
    }

    [Fact]
    public void RoundingKeepsBadNumbersOut()
    {
        Assert.Equal(0, DashboardProtocol.RoundSeconds(double.NaN));
        Assert.Equal(0, DashboardProtocol.RoundSeconds(-4));
        Assert.Equal(12.3, DashboardProtocol.RoundSeconds(12.34));
        Assert.Null(DashboardProtocol.RoundOne(double.PositiveInfinity));
        Assert.Null(DashboardProtocol.RoundOne(null));
    }
}

public class DashboardPipeServerTests
{
    static string UniqueName() => "MochiDock.Dashboard.Test." + Guid.NewGuid().ToString("N");

    static async Task<NamedPipeClientStream> ConnectAsync(string name)
    {
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        return client;
    }

    static async Task<string?> ReadLineAsync(StreamReader reader) =>
        await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));

    [Fact]
    public async Task NewClientGetsTheSnapshotThenPublishedStates()
    {
        string name = UniqueName();
        using var server = new DashboardPipeServer(name) { SnapshotOnConnect = _ => Task.FromResult<DashboardLine?>(new("{\"type\":\"state\",\"n\":0}")) };
        server.Start();
        using var pipe = await ConnectAsync(name);
        using var reader = new StreamReader(pipe, Encoding.UTF8);
        Assert.Equal("{\"type\":\"state\",\"n\":0}", await ReadLineAsync(reader));
        server.Publish("{\"type\":\"state\",\"n\":1}");
        Assert.Equal("{\"type\":\"state\",\"n\":1}", await ReadLineAsync(reader));
    }

    static DashboardLine ArtState(string title, string? thumb, string? artId) => new(new DashboardState(
        new DashboardMedia(true, title, "", "", 1, 200, thumb, artId),
        new DashboardSystem(null, null, null, null, null, null),
        new DashboardStatus("Media", 0, "")));

    static async Task<(string? Thumb, string? ArtId)> ReadArtAsync(StreamReader reader)
    {
        while (true)
        {
            using var doc = JsonDocument.Parse((await ReadLineAsync(reader))!);
            if (doc.RootElement.GetProperty("type").GetString() != "state") continue;
            var media = doc.RootElement.GetProperty("media");
            return (media.GetProperty("thumbnailBase64").GetString(), media.GetProperty("artId").GetString());
        }
    }

    [Fact]
    public async Task ArtIsRepeatedUnlessTheClientAskedForItOnce()
    {
        string name = UniqueName();
        bool handled = false;
        using var server = new DashboardPipeServer(name)
        {
            SnapshotOnConnect = _ => Task.FromResult<DashboardLine?>(ArtState("a", "AAAA", "1")),
            CommandHandler = _ => { handled = true; return Task.FromResult<string?>(null); },
        };
        server.Start();
        using var plain = await ConnectAsync(name);
        using var plainReader = new StreamReader(plain, Encoding.UTF8);
        using var once = await ConnectAsync(name);
        using var onceReader = new StreamReader(once, Encoding.UTF8);
        using var writer = new StreamWriter(once, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        Assert.Equal(("AAAA", "1"), await ReadArtAsync(plainReader));
        Assert.Equal(("AAAA", "1"), await ReadArtAsync(onceReader));
        await writer.WriteLineAsync("{\"cmd\":\"art_once\"}");
        using (var ack = JsonDocument.Parse((await ReadLineAsync(onceReader))!))
            Assert.True(ack.RootElement.GetProperty("ok").GetBoolean());

        async Task Expect(DashboardLine line, (string?, string?) whole, (string?, string?) slim)
        {
            server.Publish(line);
            Assert.Equal(whole, await ReadArtAsync(plainReader));
            Assert.Equal(slim, await ReadArtAsync(onceReader));
        }
        await Expect(ArtState("a2", "AAAA", "1"), ("AAAA", "1"), (null, "1"));   // same picture: only named
        await Expect(ArtState("b", "BBBB", "2"), ("BBBB", "2"), ("BBBB", "2"));  // a new one is sent
        await Expect(ArtState("c", null, null), (null, null), (null, null));     // no art
        await Expect(ArtState("d", "BBBB", "2"), ("BBBB", "2"), ("BBBB", "2"));  // sent again, the client dropped it
        Assert.False(handled);
    }

    [Fact]
    public async Task CommandsReachTheHandlerAndAreAcked()
    {
        string name = UniqueName();
        var received = new List<DashboardCommand>();
        using var server = new DashboardPipeServer(name)
        {
            CommandHandler = c => { lock (received) received.Add(c); return Task.FromResult<string?>(c.Kind == DashboardCommandKind.CustomAction ? "unknown actionId" : null); },
        };
        server.Start();
        using var pipe = await ConnectAsync(name);
        using var reader = new StreamReader(pipe, Encoding.UTF8);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

        await writer.WriteLineAsync("{\"cmd\":\"set_volume\",\"value\":30}");
        using (var ack = JsonDocument.Parse((await ReadLineAsync(reader))!))
        {
            Assert.Equal("ack", ack.RootElement.GetProperty("type").GetString());
            Assert.Equal("set_volume", ack.RootElement.GetProperty("command").GetString());
            Assert.True(ack.RootElement.GetProperty("ok").GetBoolean());
        }
        await writer.WriteLineAsync("{\"cmd\":\"custom_action\",\"actionId\":\"nope\"}");
        using (var ack = JsonDocument.Parse((await ReadLineAsync(reader))!))
        {
            Assert.False(ack.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal("unknown actionId", ack.RootElement.GetProperty("error").GetString());
        }
        await writer.WriteLineAsync("garbage");
        using (var ack = JsonDocument.Parse((await ReadLineAsync(reader))!))
            Assert.False(ack.RootElement.GetProperty("ok").GetBoolean());

        lock (received)
        {
            Assert.Equal(2, received.Count);
            Assert.Equal(30, received[0].Value);
        }
    }

    [Fact]
    public async Task AClientCanReconnectAfterDisconnecting()
    {
        string name = UniqueName();
        using var server = new DashboardPipeServer(name, maxClients: 1);
        server.Start();
        server.Publish("{\"n\":1}");
        for (int round = 0; round < 3; round++)
        {
            using var pipe = await ConnectAsync(name);
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            Assert.Equal("{\"n\":1}", await ReadLineAsync(reader));   // the last published state stands in for the snapshot
        }
        // Single slot: the next connect only succeeds once the server has noticed the previous client left.
        await WaitUntil(() => server.ClientCount == 0);
    }

    [Fact]
    public async Task OverLongLineDisconnectsTheClient()
    {
        string name = UniqueName();
        using var server = new DashboardPipeServer(name);
        server.Start();
        using var pipe = await ConnectAsync(name);
        await WaitUntil(() => server.ClientCount == 1);
        var junk = Encoding.ASCII.GetBytes(new string('x', DashboardProtocol.MaxCommandLineBytes + 10));
        try { await pipe.WriteAsync(junk); } catch (IOException) { }
        await WaitUntil(() => server.ClientCount == 0);
    }

    [Fact]
    public async Task StopClosesConnectedClients()
    {
        string name = UniqueName();
        var server = new DashboardPipeServer(name);
        server.Start();
        using var pipe = await ConnectAsync(name);
        await WaitUntil(() => server.ClientCount == 1);
        server.Stop(TimeSpan.FromSeconds(2));
        var buffer = new byte[16];
        int read;
        try { read = await pipe.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(5)); } catch (IOException) { read = 0; }
        Assert.Equal(0, read);
        server.Publish("{\"ignored\":true}");   // no throw after stop
    }

    static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for the pipe server.");
            await Task.Delay(20);
        }
    }
}
