using System.Text;
using MochiDock.Core;

namespace MochiDock.Tests;

public sealed class AiTokenLogTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"mochidock-tokens-{Guid.NewGuid():N}.jsonl");
    private static readonly DateTime Today = new(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc);

    public void Dispose() => File.Delete(_path);

    private static string Line(string id, int output, string time = "2026-12-22T10:00:00Z") =>
        "{\"timestamp\":\"" + time + "\",\"message\":{\"id\":\"" + id + "\",\"usage\":{\"input_tokens\":1,\"output_tokens\":" + output + "}}}";

    private (AiTokenTotals Today, AiTokenTotals Week) Read(AiTokenLog log)
    {
        log.Update(_path, AiTokenUsage.ParseClaudeEntry);
        return log.Sum(Today.AddHours(12), Today, Today.AddDays(-7));
    }

    [Fact]
    public void ReadsOnlyAppendedLines_AndCountsEachMessageOnce()
    {
        File.WriteAllText(_path, Line("a", 10) + "\n" + Line("a", 10) + "\n");
        var log = new AiTokenLog();
        Assert.Equal(10, Read(log).Today.OutputTokens);
        long first = log.BytesRead;

        File.AppendAllText(_path, Line("a", 10) + "\n" + Line("b", 5) + "\n");
        Assert.Equal(15, Read(log).Today.OutputTokens);
        Assert.True(log.BytesRead > first);
    }

    [Fact]
    public void LargeLogIsCountedInFull()
    {
        var text = new StringBuilder();
        var padding = new string('x', 100_000);
        for (int i = 0; i < 60; i++) text.Append(Line($"m{i}", 1)).Append('\n').Append("{\"pad\":\"").Append(padding).Append("\"}\n");
        File.WriteAllText(_path, text.ToString());

        Assert.True(new FileInfo(_path).Length > 4 * 1024 * 1024);
        Assert.Equal(60, Read(new AiTokenLog()).Today.OutputTokens);
    }

    [Fact]
    public void HalfWrittenLastLineIsCountedOnceWhenFinished()
    {
        string second = Line("b", 5);
        File.WriteAllText(_path, Line("a", 10) + "\n" + second[..20]);
        var log = new AiTokenLog();
        Assert.Equal(10, Read(log).Today.OutputTokens);

        File.AppendAllText(_path, second[20..]);
        Assert.Equal(15, Read(log).Today.OutputTokens);
        File.AppendAllText(_path, "\n");
        Assert.Equal(15, Read(log).Today.OutputTokens);
    }

    [Fact]
    public void RewrittenFileStartsOver()
    {
        File.WriteAllText(_path, Line("a", 10) + "\n" + Line("b", 10) + "\n");
        var log = new AiTokenLog();
        Read(log);
        File.WriteAllText(_path, Line("c", 3) + "\n");
        Assert.Equal(3, Read(log).Today.OutputTokens);
    }

    [Fact]
    public void YesterdaysUsageLeavesTodayWithoutTheFileChanging()
    {
        File.WriteAllText(_path, Line("a", 10) + "\n");
        var log = new AiTokenLog();
        Read(log);
        var nextDay = log.Sum(Today.AddHours(12), Today.AddDays(1), Today.AddDays(-6));
        Assert.Equal(0, nextDay.Today.OutputTokens);
        Assert.Equal(10, nextDay.Week.OutputTokens);
    }
}
