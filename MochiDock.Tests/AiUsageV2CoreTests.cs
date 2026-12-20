using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class AiUsageV2CoreTests
{
    [Fact]
    public void Backoff_SerializesAndDropsExpiredEntries()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var entries = new Dictionary<string, AiBackoffEntry>
        {
            ["claude"] = new(2, now.AddMinutes(5)),
            ["codex"] = new(1, now.AddMinutes(-1)),
        };

        string json = AiUsageBackoff.Serialize(entries, now);
        var parsed = AiUsageBackoff.Parse(json, now);

        Assert.Single(parsed);
        Assert.True(parsed.TryGetValue("claude", out var claude));
        Assert.Equal(2, claude.Failures);
        Assert.Equal(now.AddMinutes(5), claude.BlockedUntil);
    }

    [Fact]
    public void SimpleCache_ParsesPlainAndGzipUsageEntry()
    {
        const string org = "12345678-1234-1234-1234-123456789abc";
        string key = $"https://claude.ai/api/organizations/{org}/usage?skip_spend=1";
        string json = """{"five_hour":{"utilization":42.0},"seven_day":{"utilization":15.0}}""";
        string trailer = "\r\nDate: Sun, 20 Dec 2026 12:00:00 GMT\r\n";

        byte[] plainEntry = BuildSimpleCacheEntry(key, Encoding.UTF8.GetBytes(json + trailer));
        var parsedPlain = ChromiumSimpleCache.ParseEntry(plainEntry);
        Assert.NotNull(parsedPlain);
        Assert.Equal(org, parsedPlain.OrganizationId);
        Assert.Contains("\"five_hour\"", parsedPlain.JsonBody);
        Assert.NotNull(parsedPlain.ResponseDate);

        using var ms = new MemoryStream();
        using (var gzip = new GZipStream(ms, CompressionMode.Compress, leaveOpen: true))
            gzip.Write(Encoding.UTF8.GetBytes(json));
        byte[] gzEntry = BuildSimpleCacheEntry(key, ms.ToArray());
        var parsedGz = ChromiumSimpleCache.ParseEntry(gzEntry);
        Assert.NotNull(parsedGz);
        Assert.Equal(org, parsedGz.OrganizationId);
        Assert.Contains("\"seven_day\"", parsedGz.JsonBody);
    }

    [Fact]
    public void SimpleCache_RejectsBadMagic()
    {
        byte[] bad = new byte[64];
        Assert.Null(ChromiumSimpleCache.ReadKeyLength(bad));
        Assert.Null(ChromiumSimpleCache.ParseEntry(bad));
    }

    [Fact]
    public void ProfileDiscovery_OrdersDefaultFirstThenAlphabetical()
    {
        var profiles = AiProfileDiscovery.Discover(
            "claude",
            "Claude Code",
            @"C:\Users\u\.claude",
            new[] { @"C:\Users\u\.claude-work", @"C:\Users\u\.claude-alpha", @"C:\Users\u\.other" },
            ".claude-");

        Assert.Equal(3, profiles.Count);
        Assert.Equal("claude", profiles[0].ProviderId);
        Assert.Equal("claude:alpha", profiles[1].ProviderId);
        Assert.Equal("Claude Code (work)", profiles[2].DisplayName);
    }

    [Fact]
    public void GitHubHostsYml_ExtractsOAuthToken()
    {
        string yaml = """
            gitlab.example.com:
                oauth_token: wrong_token
            github.com:
                user: alice
                oauth_token: gho_expected123
            """;
        Assert.Equal("gho_expected123", AiProfileDiscovery.ParseGitHubHostsYmlToken(yaml));
    }

    [Fact]
    public void Pace_ComputesDeficitAndSuppressesEarlyForecast()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var span = TimeSpan.FromHours(5);

        // Halfway through 5h window with 75% used -> +25% deficit & runs out early.
        var mid = AiUsagePace.Compute(0.75, span, now.AddHours(2.5), now);
        Assert.NotNull(mid);
        Assert.True(mid.IsDeficit);
        Assert.Equal(0.5, mid.ElapsedFraction, 3);
        Assert.Equal(25.0, mid.DeltaPoints, 1);
        Assert.NotNull(mid.ProjectedRunOutAt);

        // Very early (< 1/15 elapsed) -> forecast suppressed.
        var early = AiUsagePace.Compute(0.20, span, now.AddMinutes(295), now);
        Assert.NotNull(early);
        Assert.Null(early.ProjectedRunOutAt);
    }

    [Fact]
    public void ResetPolicy_FiresOnceWhenUsedWindowRollsOver()
    {
        var policy = new AiUsageResetPolicy();
        var t0 = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        // First observation establishes baseline (no alert).
        Assert.Empty(policy.Observe("claude", "Claude Code", true,
            new[] { new AiResetWindowInput("5 hours", 0.64, t0.AddMinutes(10)) }, t0));

        // Reset passed and new window started -> fires once.
        var t1 = t0.AddMinutes(12);
        var fired = policy.Observe("claude", "Claude Code", true,
            new[] { new AiResetWindowInput("5 hours", 0.02, t1.AddHours(5)) }, t1);
        Assert.Single(fired);
        Assert.Equal("5 hours", fired[0].WindowLabel);

        // Jitter inside cooldown does not fire again.
        Assert.Empty(policy.Observe("claude", "Claude Code", true,
            new[] { new AiResetWindowInput("5 hours", 0.01, t1.AddHours(5)) }, t1.AddMinutes(2)));
    }

    private static byte[] BuildSimpleCacheEntry(string key, byte[] payload)
    {
        byte[] keyBytes = Encoding.UTF8.GetBytes(key);
        byte[] buffer = new byte[ChromiumSimpleCache.HeaderBytes + keyBytes.Length + payload.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(0, 8), ChromiumSimpleCache.EntryMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(12, 4), (uint)keyBytes.Length);
        keyBytes.CopyTo(buffer, ChromiumSimpleCache.HeaderBytes);
        payload.CopyTo(buffer, ChromiumSimpleCache.HeaderBytes + keyBytes.Length);
        return buffer;
    }
}
