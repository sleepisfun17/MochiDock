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
        policy.Evaluate(service.ScanAll(), DateTimeOffset.UtcNow);
        for (int i = 0; i < 6; i++)
        {
            File.AppendAllText(i % 2 == 0 ? first : second, Busy);
            Assert.Empty(policy.Evaluate(service.ScanAll(), DateTimeOffset.UtcNow));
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
        Assert.All(sessions, s => Assert.Equal("", s.SessionName));   // the folder is not a project name
    }

    private void WriteStatus(string status, int? process = null) => File.WriteAllText(
        Path.Combine(Directory.CreateDirectory(Path.Combine(_home, ".claude", "sessions")).FullName, "1.json"),
        $"{{\"pid\":{process ?? Environment.ProcessId},\"sessionId\":\"a\",\"cwd\":\"D:\\\\Work\\\\my-app\",\"status\":\"{status}\",\"statusUpdatedAt\":{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}}}");

    private static string Line(string json) => json.Replace("@now", DateTime.UtcNow.AddSeconds(-30).ToString("O")) + "\n";

    [Fact]
    public void ALineLargerThanTheOldTail_DoesNotEndTheSession()
    {
        string log = Write(".claude", "projects", "D--Work-my-app", "a.jsonl");
        using var service = Create();
        var policy = new AiAgentTransitionPolicy();
        policy.Evaluate(service.ScanAll(), DateTimeOffset.UtcNow);

        File.AppendAllText(log, "{\"type\":\"api-request-blob\",\"data\":\"" + new string('x', 200_000) + "\"}\n");
        var sessions = service.ScanAll();

        Assert.Equal(AiAgentState.Working, Assert.Single(sessions).State);
        Assert.Empty(policy.Evaluate(sessions, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void AHalfWrittenLineIsReadOnceItIsComplete()
    {
        string log = Write(".claude", "projects", "D--Work-my-app", "a.jsonl");
        using var service = Create();
        service.ScanAll();
        string end = Line("{\"type\":\"assistant\",\"timestamp\":\"@now\",\"message\":{\"stop_reason\":\"end_turn\",\"content\":[]}}");

        File.AppendAllText(log, end[..40]);
        Assert.Equal(AiAgentState.Working, Assert.Single(service.ScanAll()).State);
        File.AppendAllText(log, end[40..]);
        Assert.Equal(AiAgentState.Idle, Assert.Single(service.ScanAll()).State);
    }

    [Fact]
    public void ClaudeCodesOwnStatusIsUsed_AndItsFolderNamesTheProject()
    {
        Write(".claude", "projects", "D--Work-my-app", "a.jsonl");
        using var service = Create();

        WriteStatus("busy");
        var busy = Assert.Single(service.ScanAll());
        Assert.Equal((AiAgentState.Working, "my-app"), (busy.State, busy.SessionName));

        WriteStatus("waiting");
        Assert.Equal(AiAgentState.WaitingForInput, Assert.Single(service.ScanAll()).State);
    }

    [Fact]
    public void ABusySessionThatWritesNothing_IsFoundThroughItsStatus_ButNotAfterACrash()
    {
        string log = Write(".claude", "projects", "D--Work-my-app", "a.jsonl");
        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddMinutes(-20));

        WriteStatus("busy", process: int.MaxValue - 1);
        using (var afterCrash = Create()) Assert.Empty(afterCrash.ScanAll());

        WriteStatus("busy");
        using var service = Create();
        Assert.Equal(AiAgentState.Working, Assert.Single(service.ScanAll()).State);
    }

    [Fact]
    public void ACodexThreadEndsOnlyWhenItsLastTurnSaysSo_AndHelperThreadsAreLeftOut()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_home, ".codex")).FullName;
        string history = Path.Combine(folder, "thread_history_1.sqlite");
        string log = Path.Combine(folder, "rollout.jsonl");
        File.WriteAllText(log, "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\"}}\n");
        Run(history, "CREATE TABLE thread_turns (thread_id TEXT, rollout_ordinal INTEGER, status TEXT, started_at INTEGER, completed_at INTEGER)");
        Run(Path.Combine(folder, "state_5.sqlite"), "CREATE TABLE threads (id TEXT, source TEXT, cwd TEXT, title TEXT, rollout_path TEXT)",
            "INSERT INTO threads VALUES ('main', 'vscode', 'D:\\Work\\my-app', 'Fix it', '" + log + "'), ('helper', '{\"subagent\":{\"other\":\"guardian\"}}', 'D:\\Work\\my-app', '', '')");
        Run(history, "INSERT INTO thread_turns VALUES ('main', 1, 'inProgress', 1700000000, NULL), ('helper', 1, 'inProgress', 1700000000, NULL)");
        using var service = Create();

        var working = Assert.Single(service.ScanAll());
        Assert.Equal((AiAgentState.Working, "my-app", "Fix it"), (working.State, working.SessionName, working.Title));
        Assert.Equal(AiAgentStep.Thinking, working.Step);
        // The database does not change while a command runs, only the log does.
        File.AppendAllText(log, "{\"type\":\"response_item\",\"payload\":{\"type\":\"custom_tool_call\",\"call_id\":\"c\",\"name\":\"exec\",\"input\":\"tools.exec_command({})\"}}\n");
        Assert.Equal(AiAgentStep.Running, Assert.Single(service.ScanAll()).Step);

        Run(history, "UPDATE thread_turns SET status = 'interrupted', completed_at = 1700000100");
        Assert.Equal(AiAgentState.Stopped, Assert.Single(service.ScanAll()).State);
        Run(history, "INSERT INTO thread_turns VALUES ('main', 2, 'inProgress', 1700000200, NULL)");
        Assert.Equal(AiAgentState.Working, Assert.Single(service.ScanAll()).State);
        Run(history, "UPDATE thread_turns SET status = 'completed', completed_at = 1700000300 WHERE rollout_ordinal = 2");
        Assert.Equal(AiAgentState.Idle, Assert.Single(service.ScanAll()).State);
    }

    private static void Run(string database, params string[] commands)
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={database};Pooling=False");
        connection.Open();
        foreach (var text in commands)
        {
            using var command = connection.CreateCommand();
            command.CommandText = text;
            command.ExecuteNonQuery();
        }
        connection.Close();
        File.SetLastWriteTimeUtc(database, DateTime.UtcNow.AddTicks(Random.Shared.Next(1, 1_000_000)));   // a change within the same clock tick is seen too
    }

    [Fact]
    public void EnsureWatchers_ThrottlesWhenNoAgentFoldersExist()
    {
        using var service = Create();
        service.StartWatchingWithoutTimer();

        Assert.Empty(service.ScanAll());
        Assert.Empty(service.ScanAll());
        Assert.Empty(service.ScanAll());

        Assert.Equal(1, service.WatcherCheckCount);
    }

    [Fact]
    public async Task WatcherReportsNewTranscripts_AlsoAfterTheFolderIsRecreated()
    {
        string root = Path.Combine(_home, ".claude", "projects");
        Directory.CreateDirectory(root);
        using var service = new AiAgentActivityService(_home, Path.Combine(_home, "roaming"), watcherRetryInterval: TimeSpan.FromMilliseconds(50));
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
