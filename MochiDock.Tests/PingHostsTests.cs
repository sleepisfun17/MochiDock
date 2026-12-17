using MochiDock.Core;

namespace MochiDock.Tests;

public class PingHostsTests
{
    [Fact]
    public void TheMainHostComesFirstThenTheBackupsWithoutRepeats() =>
        Assert.Equal(["game.example.com", "8.8.8.8", "9.9.9.9"], PingHosts.Build("game.example.com", "8.8.8.8, 9.9.9.9, GAME.example.com, 8.8.8.8"));

    [Theory]
    [InlineData("", "1.1.1.1")]
    [InlineData("two words", "1.1.1.1")]
    [InlineData("http://x.com", "1.1.1.1")]
    public void AnInvalidMainHostFallsBackToTheDefault(string primary, string expected) =>
        Assert.Equal(expected, PingHosts.Build(primary, "")[0]);

    [Fact]
    public void BackupsCanBeEmptyAndInvalidOnesAreReported()
    {
        Assert.Equal(["1.1.1.1"], PingHosts.Build("1.1.1.1", ""));
        Assert.Equal(["1.1.1.1"], PingHosts.Build("1.1.1.1", null));
        var parsed = PingHosts.Parse("8.8.8.8; nope/x  9.9.9.9,host:80", out var rejected);
        Assert.Equal(["8.8.8.8", "9.9.9.9"], parsed);
        Assert.Equal(["nope/x", "host:80"], rejected);
    }

    [Fact]
    public void NoMoreThanTheLimitOfBackupsAreKept() =>
        Assert.Equal(PingHosts.MaxBackups, PingHosts.Parse("1.1.1.1 1.0.0.1 8.8.8.8 8.8.4.4 9.9.9.9 4.2.2.2").Count);

    [Fact]
    public async Task TheMainHostAnsweringIsEnoughAndTheBackupsAreNotAsked()
    {
        var asked = new List<string>();
        var answer = await PingHosts.FirstAnswerAsync(["a", "b", "c"], host => { lock (asked) asked.Add(host); return Task.FromResult(host == "a" ? 12L : 5L); });
        Assert.Equal(new PingAnswer(12, "a"), answer);
        Assert.Equal(["a"], asked);
    }

    [Fact]
    public async Task ABackupAnswersWhenTheMainHostDoesNot()
    {
        var answer = await PingHosts.FirstAnswerAsync(["a", "b", "c"], host => Task.FromResult(host == "c" ? 30L : -1L));
        Assert.Equal(new PingAnswer(30, "c"), answer);
    }

    [Fact]
    public async Task TheFastestBackupWinsAndSlowFailuresDoNotHoldItUp()
    {
        var answer = await PingHosts.FirstAnswerAsync(["a", "b", "c"], async host =>
        {
            if (host == "a") return -1;
            if (host == "b") { await Task.Delay(2000); return -1; }
            return 25;
        });
        Assert.Equal(new PingAnswer(25, "c"), answer);
    }

    [Fact]
    public async Task NoAnswerAtAllMeansNull() =>
        Assert.Null(await PingHosts.FirstAnswerAsync(["a", "b", "c"], _ => Task.FromResult(-1L)));

    [Fact]
    public async Task AnEmptyListMeansNull() =>
        Assert.Null(await PingHosts.FirstAnswerAsync([], _ => Task.FromResult(5L)));

    [Fact]
    public void OldSettingsWithoutBackupsGetTheDefaultsAndAClearedListStaysEmpty()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<MochiDock.Models.AppSettings>("{\"PingHost\":\"1.1.1.1\"}")!;
        Assert.Equal(PingHosts.DefaultBackups, old.PingBackupHosts);
        var cleared = System.Text.Json.JsonSerializer.Deserialize<MochiDock.Models.AppSettings>("{\"PingBackupHosts\":\"\"}")!;
        cleared.Normalize();
        Assert.Equal("", cleared.PingBackupHosts);
        var nulled = System.Text.Json.JsonSerializer.Deserialize<MochiDock.Models.AppSettings>("{\"PingBackupHosts\":null}")!;
        nulled.Normalize();
        Assert.Equal(PingHosts.DefaultBackups, nulled.PingBackupHosts);
    }
}
