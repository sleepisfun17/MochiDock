using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Tests;

public sealed class AiAgentActivityServiceTests : IDisposable
{
    private const string Busy = "{\"type\":\"user\",\"message\":{\"content\":\"go\"}}\n";
    private readonly string _home = Path.Combine(Path.GetTempPath(), $"mochidock-agents-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try { Directory.Delete(_home, true); } catch (DirectoryNotFoundException) { }
    }

    private AiAgentActivityService Create() => new(_home, Path.Combine(_home, "roaming"));

    private string Write(params string[] parts)
    {
        string path = Path.Combine(new[] { _home }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Busy);
        return path;
    }

    private static async Task<List<AiAgentSession>> ScanUntil(AiAgentActivityService service, int count)
    {
        var sessions = service.ScanAll();
        for (int i = 0; i < 100 && sessions.Count != count; i++)
        {
            await Task.Delay(50);
            sessions = service.ScanAll();
        }
        return sessions;
    }

    [Fact]
    public void TwoBusySessions_AreBothTracked_AndTakingTurnsFinishesNeither()
    {
        string first = Write(".claude", "projects", "D--Project-One", "a.jsonl");
        string second = Write(".claude", "projects", "D--Project-Two", "b.jsonl");
        using var service = Create();
        var policy = new AiAgentTransitionPolicy();

        Assert.Equal(2, service.ScanAll().Count);
        policy.Evaluate(service.ScanAll());
        for (int i = 0; i < 6; i++)
        {
            File.AppendAllText(i % 2 == 0 ? first : second, Busy);
            Assert.Empty(policy.Evaluate(service.ScanAll()));
        }
    }

    [Fact]
    public void AntigravityConversations_HaveTheirOwnIdsAndAReadableName()
    {
        string line = "{\"type\":\"USER_INPUT\"}\n";
        foreach (var id in new[] { "one", "two" })
            File.WriteAllText(Write(".gemini", "antigravity", "brain", id, ".system_generated", "logs", "transcript.jsonl"), line);
        using var service = Create();

        var sessions = service.ScanAll();

        Assert.Equal(2, sessions.Select(s => s.SessionId).Distinct().Count());
        Assert.All(sessions, s => Assert.Equal("Antigravity session", s.SessionName));
    }

    [Fact]
    public async Task WatcherReportsNewTranscripts_AlsoAfterTheFolderIsRecreated()
    {
        string root = Path.Combine(_home, ".claude", "projects");
        Directory.CreateDirectory(root);
        using var service = Create();
        service.StartWatchingWithoutTimer();
        Assert.Empty(service.ScanAll());

        Write(".claude", "projects", "D--Project-One", "a.jsonl");
        Assert.Single(await ScanUntil(service, 1));

        Directory.Delete(root, true);
        Assert.Empty(await ScanUntil(service, 0));
        Directory.CreateDirectory(root);
        await Task.Delay(200);
        service.ScanAll();

        Write(".claude", "projects", "D--Project-Two", "b.jsonl");
        Assert.Single(await ScanUntil(service, 1));
    }
}
