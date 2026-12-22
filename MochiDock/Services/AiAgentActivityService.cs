using System;
using System.Collections.Concurrent;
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

    private static readonly TimeSpan ActiveFileKeepWindow = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan WatcherRetryInterval = TimeSpan.FromSeconds(30);

    private readonly AiAgentTransitionPolicy _transitions = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _gate = new();
    private System.Threading.Timer? _timer;
    private bool _running;
    private bool _disposed;
    private int _polling;

    // Last-seen file signatures (mtime + size) so unchanged databases/logs cost zero work.
    private (DateTime DbTime, long DbLen, DateTime WalTime, long WalLen) _cursorSig;
    private List<AiAgentSession> _cursorCache = new();
    private (DateTime DbTime, long DbLen, DateTime WalTime, long WalLen) _codexSig;
    private List<AiAgentSession> _codexCache = new();

    // Watcher-tracked candidate transcript files keyed by providerId -> (path -> lastSeenUtc).
    private readonly ConcurrentDictionary<string, DateTime> _antigravityCandidates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _claudeCandidates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime LastWriteUtc, long Length, string? Tail)> _tailCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase); // by root
    private DateTime _lastWatcherCheckUtc;
    private volatile bool _initialScanDone;

    private readonly string _cursorDb;
    private readonly string _codexDir;
    private readonly string _claudeProjectsDir;
    private readonly string[] _antigravityRoots;

    public AiAgentActivityService()
        : this(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),
            Environment.GetEnvironmentVariable("CODEX_HOME"))
    {
    }

    internal AiAgentActivityService(string home, string roaming, string? claudeConfigDir = null, string? codexHome = null)
    {
        _cursorDb = Path.Combine(roaming, "Cursor", "User", "globalStorage", "state.vscdb");
        _codexDir = codexHome ?? Path.Combine(home, ".codex");
        _claudeProjectsDir = Path.Combine(claudeConfigDir ?? Path.Combine(home, ".claude"), "projects");
        _antigravityRoots = new[]
        {
            Path.Combine(home, ".gemini", "antigravity"),
            Path.Combine(home, ".t3", "userdata", "providers", "antigravity"),
        };
    }

    /// <summary>Lets tests attach watchers and scan by hand, without the poll timer.</summary>
    internal void StartWatchingWithoutTimer()
    {
        lock (_gate) _running = true;
    }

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
            _initialScanDone = false;
            DisposeWatchersLocked();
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
            DisposeWatchersLocked();
        }
        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    private void DisposeWatchersLocked()
    {
        foreach (var w in _watchers.Values)
        {
            try { w.Dispose(); } catch { }
        }
        _watchers.Clear();
    }

    private void DropWatcherLocked(string root)
    {
        if (!_watchers.Remove(root, out var watcher)) return;
        try { watcher.Dispose(); } catch { }
        _lastWatcherCheckUtc = default;   // recreate on the next scan
        _initialScanDone = false;         // and pick up what was written meanwhile
    }

    private void EnsureWatchers()
    {
        var now = DateTime.UtcNow;
        var targets = _antigravityRoots
            .Select(root => (Root: root, Filter: "transcript.jsonl", Bucket: _antigravityCandidates))
            .Append((Root: _claudeProjectsDir, Filter: "*.jsonl", Bucket: _claudeCandidates));

        lock (_gate)
        {
            if (_disposed || !_running) return;
            if (_watchers.Count > 0 && now - _lastWatcherCheckUtc < WatcherRetryInterval) return;
            _lastWatcherCheckUtc = now;

            foreach (var (root, filter, bucket) in targets)
            {
                if (!Directory.Exists(root)) { DropWatcherLocked(root); continue; }
                if (_watchers.ContainsKey(root)) continue;
                try
                {
                    var watcher = new FileSystemWatcher(root, filter)
                    {
                        IncludeSubdirectories = true,
                        NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                        InternalBufferSize = 32 * 1024,
                    };
                    watcher.Changed += (_, e) => RecordCandidate(bucket, e.FullPath);
                    watcher.Created += (_, e) => RecordCandidate(bucket, e.FullPath);
                    watcher.Renamed += (_, e) => RecordCandidate(bucket, e.FullPath);
                    // Raised on a buffer overflow and when the watched folder is deleted: replace the watcher.
                    watcher.Error += (_, _) => { lock (_gate) DropWatcherLocked(root); };
                    watcher.EnableRaisingEvents = true;
                    _watchers[root] = watcher;
                    _initialScanDone = false;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            }
        }
    }

    private static void RecordCandidate(ConcurrentDictionary<string, DateTime> bucket, string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath)) return;
        if (fullPath.Contains($"{Path.DirectorySeparatorChar}subagents{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)) return;
        bucket[fullPath] = DateTime.UtcNow;
    }

    private async Task PollSafeAsync()
    {
        if (_disposed || _shutdown.IsCancellationRequested) return;
        if (Interlocked.CompareExchange(ref _polling, 1, 0) != 0) return;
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
        finally
        {
            Volatile.Write(ref _polling, 0);
        }
    }

    internal List<AiAgentSession> ScanAll()
    {
        var results = new List<AiAgentSession>();
        var nowUtc = DateTimeOffset.UtcNow;

        EnsureWatchers();

        if (!_initialScanDone)
        {
            _initialScanDone = true;
            var cutoff = nowUtc.UtcDateTime - ActiveFileKeepWindow;
            SeedRecentCandidates(_antigravityRoots, "transcript.jsonl", _antigravityCandidates, cutoff);
            SeedRecentCandidates(new[] { _claudeProjectsDir }, "*.jsonl", _claudeCandidates, cutoff);
        }

        results.AddRange(ScanCursor(_cursorDb, nowUtc));
        results.AddRange(ScanCodex(nowUtc));
        results.AddRange(EvaluateCandidates("antigravity", "Antigravity", _antigravityCandidates, AntigravityActiveWindow, nowUtc));
        results.AddRange(EvaluateCandidates("claude", "Claude Code", _claudeCandidates, ClaudeActiveWindow, nowUtc));

        return results;
    }

    private static (DateTime DbTime, long DbLen, DateTime WalTime, long WalLen) GetDbSignature(string path)
    {
        var db = new FileInfo(path);
        if (!db.Exists) return (DateTime.MinValue, 0, DateTime.MinValue, 0);
        var wal = new FileInfo(path + "-wal");
        return (db.LastWriteTimeUtc, db.Length, wal.Exists ? wal.LastWriteTimeUtc : DateTime.MinValue, wal.Exists ? wal.Length : 0);
    }

    private List<AiAgentSession> ScanCursor(string dbPath, DateTimeOffset nowUtc)
    {
        var sig = GetDbSignature(dbPath);
        if (sig.DbTime == DateTime.MinValue) return new();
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

    private List<AiAgentSession> ScanCodex(DateTimeOffset nowUtc)
    {
        string turnsDb = Path.Combine(_codexDir, "thread_history_1.sqlite");
        var sig = GetDbSignature(turnsDb);
        if (sig.DbTime == DateTime.MinValue) return new();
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

    private string? ReadTailCached(string path, DateTime lastWriteUtc, long length, int maxBytes = 32 * 1024)
    {
        if (_tailCache.TryGetValue(path, out var cached) &&
            cached.LastWriteUtc == lastWriteUtc &&
            cached.Length == length)
        {
            return cached.Tail;
        }
        string? tail = ReadTail(path, maxBytes);
        _tailCache[path] = (lastWriteUtc, length, tail);
        return tail;
    }

    private static void SeedRecentCandidates(
        IEnumerable<string> roots,
        string pattern,
        ConcurrentDictionary<string, DateTime> bucket,
        DateTime cutoffUtc)
    {
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var file in new DirectoryInfo(root).EnumerateFiles(pattern, SearchOption.AllDirectories))
                {
                    if (file.LastWriteTimeUtc >= cutoffUtc) RecordCandidate(bucket, file.FullName);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private List<AiAgentSession> EvaluateCandidates(
        string providerId,
        string providerName,
        ConcurrentDictionary<string, DateTime> bucket,
        TimeSpan activeWindow,
        DateTimeOffset nowUtc)
    {
        var list = new List<AiAgentSession>();
        if (bucket.IsEmpty) return list;

        var cutoff = nowUtc.UtcDateTime - ActiveFileKeepWindow;
        // Every recently written transcript is its own session. Following only the newest one reported a
        // "finished" each time two busy sessions took turns writing.
        foreach (var path in bucket.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            FileInfo info;
            try
            {
                info = new FileInfo(path);
                if (!info.Exists || info.LastWriteTimeUtc < cutoff)
                {
                    bucket.TryRemove(path, out _);
                    _tailCache.Remove(path);
                    continue;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                bucket.TryRemove(path, out _);
                continue;
            }

            var quiet = nowUtc.UtcDateTime - info.LastWriteTimeUtc;
            string? tail = ReadTailCached(info.FullName, info.LastWriteTimeUtc, info.Length);
            AiAgentState? state = providerId switch
            {
                "antigravity" => AiAgentTransitionPolicy.ClassifyAntigravityTail(tail, quiet),
                "claude" => AiAgentTransitionPolicy.ClassifyClaudeTail(tail, quiet),
                _ => quiet <= activeWindow ? AiAgentState.Working : AiAgentState.Idle,
            };
            if (state is null or AiAgentState.Idle) continue;

            // Antigravity keeps each conversation in <id>/.system_generated/logs, so the folder is not a project name.
            bool generated = info.FullName.Contains(".system_generated", StringComparison.OrdinalIgnoreCase);
            list.Add(new AiAgentSession(
                $"{providerId}:{info.FullName}",
                providerId,
                providerName,
                generated ? $"{providerName} session" : AiProjectAttribution.ShortProjectName(info.Directory?.Name),
                state == AiAgentState.WaitingForInput ? "Waiting for input" : "Working",
                state.Value,
                new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)));
        }
        return list;
    }
}
