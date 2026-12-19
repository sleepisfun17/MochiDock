using System;
using MochiDock.Core;

public class AiTokenUsageTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(850, "850")]
    [InlineData(1_450, "1.5k")]
    [InlineData(142_300, "142k")]
    [InlineData(1_250_000, "1.3M")]
    public void FormatCompactHandlesRanges(long count, string expected) =>
        Assert.Equal(expected, AiTokenUsage.FormatCompact(count));

    [Fact]
    public void FormatSummaryPrefersTodayThenWeek()
    {
        var today = new AiTokenTotals(142_000, 18_000, 50_000);
        var week = new AiTokenTotals(1_200_000, 210_000, 0);
        Assert.Equal("Tokens today: 142k in · 18k out", AiTokenUsage.FormatSummary(today, week));
        Assert.Equal("Tokens (7d): 1.2M in · 210k out", AiTokenUsage.FormatSummary(default, week));
        Assert.Equal("", AiTokenUsage.FormatSummary(default, default));
    }

    [Fact]
    public void ParsesClaudeCodexAndAntigravityLines()
    {
        var claude = AiTokenUsage.ParseClaudeLine("""{"timestamp":"2026-12-19T01:00:00Z","message":{"usage":{"input_tokens":1200,"output_tokens":340,"cache_read_input_tokens":500}}}""");
        Assert.NotNull(claude);
        Assert.Equal(1200, claude.Value.Tokens.InputTokens);
        Assert.Equal(340, claude.Value.Tokens.OutputTokens);
        Assert.Equal(500, claude.Value.Tokens.CachedTokens);

        var codex = AiTokenUsage.ParseCodexLine("""{"timestamp":"2026-12-19T01:00:00Z","payload":{"info":{"last_token_usage":{"input_tokens":2000,"output_tokens":450,"cached_input_tokens":800}}}}""");
        Assert.NotNull(codex);
        Assert.Equal(2000, codex.Value.Tokens.InputTokens);
        Assert.Equal(450, codex.Value.Tokens.OutputTokens);

        var agy = AiTokenUsage.ParseAntigravityLine("""{"timestamp":"2026-12-19T01:00:00Z","usageMetadata":{"promptTokenCount":900,"candidatesTokenCount":250}}""");
        Assert.NotNull(agy);
        Assert.Equal(900, agy.Value.Tokens.InputTokens);
        Assert.Equal(250, agy.Value.Tokens.OutputTokens);
    }

    [Fact]
    public void ParsesAgyUsageJsonShortestWindowFirst()
    {
        const string json = """
        {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
          {"name":"Gemini Models","buckets":[
            {"id":"gemini-weekly","window":"weekly","remaining_fraction":0.10,"reset_time":"2026-12-20T00:51:26Z"},
            {"id":"gemini-5h","window":"5h","remaining_fraction":0.78,"reset_time":"2026-12-19T05:47:00Z"}
          ]},
          {"name":"Claude and GPT models","buckets":[
            {"id":"3p-weekly","window":"weekly","remaining_fraction":0.97,"reset_time":"2026-12-24T03:09:32Z"},
            {"id":"3p-5h","window":"5h","remaining_fraction":1}
          ]}
        ]}}}
        """;
        var now = new DateTimeOffset(2026, 12, 19, 1, 0, 0, TimeSpan.Zero);
        var geminiOnly = AiUsageParsing.ReadAntigravityCliUsage(json, now, includePartnerPool: false);
        Assert.NotNull(geminiOnly);
        Assert.Equal(2, geminiOnly.Gauges.Count);
        Assert.Equal("Gemini, 5 hours", geminiOnly.Gauges[0].Label);
        Assert.Equal(0.22, geminiOnly.Gauges[0].Used, 2);
        Assert.Equal("Gemini, 7 days", geminiOnly.Gauges[1].Label);
        Assert.Equal(0.90, geminiOnly.Gauges[1].Used, 2);

        var withPartner = AiUsageParsing.ReadAntigravityCliUsage(json, now, includePartnerPool: true);
        Assert.NotNull(withPartner);
        Assert.Equal(4, withPartner.Gauges.Count);
        Assert.Equal("Claude / GPT, 5 hours", withPartner.Gauges[2].Label);
        Assert.Equal(0.0, withPartner.Gauges[2].Used, 2);
    }

    [Fact]
    public void ClaudeMessageRepeatedOnSeveralLinesCountsOnce()
    {
        string Line(string id, int output) =>
            """{"timestamp":"2026-12-19T01:00:00Z","message":{"id":"ID","usage":{"input_tokens":100,"output_tokens":OUT,"cache_read_input_tokens":50}}}""".Replace("ID", id).Replace("OUT", output.ToString());
        string[] lines = [Line("msg_a", 20), Line("msg_a", 20), Line("msg_a", 20), Line("msg_b", 30)];

        var (today, week) = AiTokenUsage.SumLines(lines, AiTokenUsage.ParseClaudeEntry,
            new DateTime(2026, 12, 19, 2, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal(200, today.InputTokens);
        Assert.Equal(50, today.OutputTokens);
        Assert.Equal(100, today.CachedTokens);
        Assert.Equal(today, week);
    }

    [Fact]
    public void LinesWithoutAKeyAreAllCountedAndOldLinesOnlyReachTheWeek()
    {
        const string codex = """{"timestamp":"2026-12-19T01:00:00Z","payload":{"info":{"last_token_usage":{"input_tokens":10,"output_tokens":5}}}}""";
        const string older = """{"timestamp":"2026-12-15T01:00:00Z","payload":{"info":{"last_token_usage":{"input_tokens":7,"output_tokens":3}}}}""";
        (DateTimeOffset? Timestamp, AiTokenTotals Tokens, string? Key)? Parse(string line) =>
            AiTokenUsage.ParseCodexLine(line) is { } p ? (p.Timestamp, p.Tokens, (string?)null) : null;

        var (today, week) = AiTokenUsage.SumLines([codex, codex, older], Parse,
            new DateTime(2026, 12, 19, 2, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal(20, today.InputTokens);
        Assert.Equal(27, week.InputTokens);
    }
}
