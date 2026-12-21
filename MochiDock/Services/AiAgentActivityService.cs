using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Lightweight, read-only, mtime-gated monitor for live AI coding agent activity across standalone CLIs,
/// IDEs, and T3 Code (Cursor, Codex, Antigravity, and Claude Code). Zero hook binaries or config edits.
/// </summary>
public sealed class AiAgentActivityService : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan AntigravityActiveWindow = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan ClaudeActiveWindow = TimeSpan.FromSeconds(12);

    private readonly AiAgentTransitionPolicy _transitions = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _gate = new();
    private System.Threading.Timer? _timer;
    private bool _running;
    private bool _disposed;

    // Last-seen file signatures so unchanged databases/logs cost zero work.
    private (DateTime Db, DateTime Wal) _cursorSig;
    private List<AiAgentSession> _cursorCache = new();
    private (DateTime Db, DateTime Wal) _codexSig;
    private List<AiAgentSession> _codexCache = new();

    public IReadOnlyList<AiAgentSession> ActiveSessions { get; private set; } = Array.Empty<AiAgentSession>();

    public event Action<IReadOnlyList<AiAgentSession>>? SessionsChanged;
    public event Action<AiAgentTransition>? TransitionDetected;

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _running) return;
            _running = true;
            _timer = new System.Threading.Timer(_ => _ = PollSafeAsync(), null, TimeSpan.FromSeconds(2), PollInterval);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _running = false;
            _timer?.Dispose();
            _timer = null;
            _transitions.Reset();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _running = false;
            _timer?.Dispose();
            _timer = null;
        }
        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    private async Task PollSafeAsync()
    {
        if (_disposed || _shutdown.IsCancellationRequested) return;
        try
        {
            var sessions = await Task.Run(ScanAll, _shutdown.Token);
            bool changed = !sessions.SequenceEqual(ActiveSessions);
            ActiveSessions = sessions;
            if (changed) SessionsChanged?.Invoke(sessions);

            foreach (var tr in _transitions.Evaluate(sessions))
                TransitionDetected?.Invoke(tr);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("AiAgentActivity", ex); }
    }

    private List<AiAgentSession> ScanAll()
    {
        var results = new List<AiAgentSession>();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var nowUtc = DateTimeOffset.UtcNow;

        results.AddRange(ScanCursor(Path.Combine(roaming, "Cursor", "User", "globalStorage", "state.vscdb"), nowUtc));
        results.AddRange(ScanCodex(home, nowUtc));
        results.AddRange(ScanTranscriptMtime(
            "antigravity",
            "Antigravity",
            new[]
            {
                Path.Combine(home, ".gemini", "antigravity"),
                Path.Combine(home, ".t3", "userdata", "providers", "antigravity"),
            },
            "transcript.jsonl",
            AntigravityActiveWindow,
            nowUtc));
        results.AddRange(ScanTranscriptMtime(
            "claude",
            "Claude Code",
            new[] { Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(home, ".claude"), "projects") },
            "*.jsonl",
            ClaudeActiveWindow,
            nowUtc));

        return results;
    }

    private static (DateTime Db, DateTime Wal) GetDbSignature(string path) =>
        (File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue,
         File.Exists(path + "-wal") ? File.GetLastWriteTimeUtc(path + "-wal") : DateTime.MinValue);

    private List<AiAgentSession> ScanCursor(string dbPath, DateTimeOffset nowUtc)
    {
        var sig = GetDbSignature(dbPath);
        if (sig.Db == DateTime.MinValue) return new();
        if (sig == _cursorSig) return _cursorCache;
        _cursorSig = sig;

        var list = new List<AiAgentSession>();
        try
        {
            using var conn = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly;Pooling=False;");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM composerHeaders WHERE isArchived = 0 ORDER BY recency DESC LIMIT 20";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (reader.IsDBNull(0)) continue;
                using var doc = JsonDocument.Parse(reader.GetString(0));
                var root = doc.RootElement;
                string? id = root.TryGetProperty("composerId", out var idEl) ? idEl.GetString() : null;
                if (string.IsNullOrEmpty(id)) continue;

                bool waiting = (root.TryGetProperty("hasBlockingPendingActions", out var b1) && b1.ValueKind == JsonValueKind.True)
                    || (root.TryGetProperty("hasPendingPlan", out var b2) && b2.ValueKind == JsonValueKind.True);
                bool running = root.TryGetProperty("unfinishedRunAt", out var r) && r.ValueKind == JsonValueKind.Number;
                if (!waiting && !running) continue;

                string name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "Cursor chat" : "Cursor chat";
                list.Add(new AiAgentSession(
                    $"cursor:{id}",
                    "cursor",
                    "Cursor",
                    name,
                    waiting ? "Waiting for input" : "Working",
                    waiting ? AiAgentState.WaitingForInput : AiAgentState.Working,
                    nowUtc));
            }
        }
        catch (Exception) { }
        _cursorCache = list;
        return list;
    }

    private List<AiAgentSession> ScanCodex(string home, DateTimeOffset nowUtc)
    {
        string codexDir = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(home, ".codex");
        string turnsDb = Path.Combine(codexDir, "thread_history_1.sqlite");
        var sig = GetDbSignature(turnsDb);
        if (sig.Db == DateTime.MinValue) return new();
        if (sig == _codexSig) return _codexCache;
        _codexSig = sig;

        var list = new List<AiAgentSession>();
        try
        {
            using var conn = new SqliteConnection($"Data Source={turnsDb};Mode=ReadOnly;Pooling=False;");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT thread_id FROM thread_turns WHERE status = 'inProgress' AND (completed_at IS NULL OR completed_at = '') LIMIT 5";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (reader.IsDBNull(0)) continue;
                string tid = reader.GetString(0);
                list.Add(new AiAgentSession($"codex:{tid}", "codex", "Codex", "Codex session", "Working", AiAgentState.Working, nowUtc));
            }
        }
        catch (Exception) { }
        _codexCache = list;
        return list;
    }

    private static string? ReadTail(string path, int maxBytes = 32 * 1024)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long len = stream.Length;
            if (len == 0) return null;
            stream.Seek(Math.Max(0, len - maxBytes), SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception) { return null; }
    }

    private static List<AiAgentSession> ScanTranscriptMtime(
        string providerId,
        string providerName,
        IEnumerable<string> roots,
        string pattern,
        TimeSpan activeWindow,
        DateTimeOffset nowUtc)
    {
        var list = new List<AiAgentSession>();
        var cutoff = nowUtc.UtcDateTime - TimeSpan.FromSeconds(75);
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                var newest = new DirectoryInfo(root)
                    .EnumerateFiles(pattern, SearchOption.AllDirectories)
                    .Where(f => !f.FullName.Contains($"{Path.DirectorySeparatorChar}subagents{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (newest == null || newest.LastWriteTimeUtc < cutoff) continue;

                var quiet = nowUtc.UtcDateTime - newest.LastWriteTimeUtc;
                string? tail = ReadTail(newest.FullName);
                AiAgentState? state = providerId switch
                {
                    "antigravity" => AiAgentTransitionPolicy.ClassifyAntigravityTail(tail, quiet),
                    "claude" => AiAgentTransitionPolicy.ClassifyClaudeTail(tail, quiet),
                    _ => quiet <= activeWindow ? AiAgentState.Working : AiAgentState.Idle,
                };
                if (state is null or AiAgentState.Idle) continue;

                list.Add(new AiAgentSession(
                    $"{providerId}:{newest.Directory?.Name ?? newest.Name}",
                    providerId,
                    providerName,
                    AiProjectAttribution.ShortProjectName(newest.Directory?.Name),
                    state == AiAgentState.WaitingForInput ? "Waiting for input" : "Working",
                    state.Value,
                    new DateTimeOffset(newest.LastWriteTimeUtc, TimeSpan.Zero)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }
}
