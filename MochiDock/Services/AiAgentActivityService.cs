using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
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
    // How long a session that is over stays listed, and what counts as recent at startup.
    private static readonly TimeSpan ActiveFileKeepWindow = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan ForgetLogAfter = TimeSpan.FromHours(12);
    private const int AntigravityTailBytes = 256 * 1024;
    private const int CodexTailBytes = 256 * 1024;
    private const int ClaudeFirstReadBytes = 4 * 1024 * 1024;
    private const long ClaudeCatchUpBytes = 32 * 1024 * 1024;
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
    private readonly Dictionary<string, string> _codexLogs = new(StringComparer.Ordinal);   // session -> its log, while it works

    // Watcher-tracked candidate transcript files keyed by providerId -> (path -> lastSeenUtc).
    private readonly ConcurrentDictionary<string, DateTime> _antigravityCandidates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _claudeCandidates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime LastWriteUtc, long Length, string? Tail)> _tailCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (AiAgentState State, DateTimeOffset Since)> _antigravityStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ClaudeLog> _claudeLogs = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _claudeWithoutLog = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase); // by root
    private DateTime _lastWatcherCheckUtc;
    internal int WatcherCheckCount { get; private set; }
    private volatile bool _initialScanDone;

    private readonly string _cursorDb;
    private readonly string _codexDir;
    private readonly string _claudeProjectsDir;
    private readonly string _claudeSessionsDir;
    private readonly string[] _antigravityRoots;
    private readonly TimeSpan _watcherRetryInterval;

    public AiAgentActivityService()
        : this(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),
            Environment.GetEnvironmentVariable("CODEX_HOME"))
    {
    }

    internal AiAgentActivityService(string home, string roaming, string? claudeConfigDir = null, string? codexHome = null, TimeSpan? watcherRetryInterval = null)
    {
        _watcherRetryInterval = watcherRetryInterval ?? WatcherRetryInterval;
        _cursorDb = Path.Combine(roaming, "Cursor", "User", "globalStorage", "state.vscdb");
        _codexDir = codexHome ?? Path.Combine(home, ".codex");
        _claudeProjectsDir = Path.Combine(claudeConfigDir ?? Path.Combine(home, ".claude"), "projects");
        _claudeSessionsDir = Path.Combine(claudeConfigDir ?? Path.Combine(home, ".claude"), "sessions");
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

    /// <summary>The sessions that are working or waiting; those that are over are left out.</summary>
    public IReadOnlyList<AiAgentSession> ActiveSessions { get; private set; } = Array.Empty<AiAgentSession>();

    public event Action<IReadOnlyList<AiAgentSession>>? SessionsChanged;
    /// <summary>Everything that changed at one check.</summary>
    public event Action<IReadOnlyList<AiAgentTransition>>? TransitionsDetected;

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
            _lastWatcherCheckUtc = default;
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
            if (_lastWatcherCheckUtc != default && now - _lastWatcherCheckUtc < _watcherRetryInterval) return;
            _lastWatcherCheckUtc = now;
            WatcherCheckCount++;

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
            var active = sessions.Where(s => s.IsActive).ToList();
            bool changed = !active.SequenceEqual(ActiveSessions);
            ActiveSessions = active;
            if (changed) SessionsChanged?.Invoke(active);

            if (_transitions.Evaluate(sessions, DateTimeOffset.UtcNow) is { Count: > 0 } transitions)
                TransitionsDetected?.Invoke(transitions);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("AiAgentActivity", ex); }
        finally
        {
            Volatile.Write(ref _polling, 0);
        }
    }

    /// <summary>All known sessions, also those that just ended.</summary>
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
        results.AddRange(ScanCodex(nowUtc).Select(WithCodexStep));
        results.AddRange(ScanAntigravity(nowUtc));
        results.AddRange(ScanClaude(nowUtc));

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

                string name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var since = running && r.TryGetInt64(out long startedMs) && startedMs is > 0 and < 253402300800000
                    ? DateTimeOffset.FromUnixTimeMilliseconds(startedMs)
                    : _cursorCache.FirstOrDefault(s => s.IsActive && s.SessionId == $"cursor:{id}")?.SinceUtc ?? nowUtc;
                list.Add(new AiAgentSession(
                    $"cursor:{id}",
                    "cursor",
                    "Cursor",
                    "",
                    waiting ? "Waiting for input" : "Working",
                    waiting ? AiAgentState.WaitingForInput : AiAgentState.Working,
                    since) { Title = name });
            }
        }
        catch (Exception) { return _cursorCache; }   // busy or changed: what was known stays, and the next check reads again
        // Cursor only lists what runs; a run that is gone from a list that could be read has ended.
        list.AddRange(_cursorCache.Where(s => s.IsActive && list.All(now => now.SessionId != s.SessionId)).ToList()
            .Select(s => s with { State = AiAgentState.Idle, Detail = "Finished" }));
        _cursorSig = sig;
        _cursorCache = list;
        return list;
    }

    private List<AiAgentSession> ScanCodex(DateTimeOffset nowUtc)
    {
        string turnsDb = Path.Combine(_codexDir, "thread_history_1.sqlite");
        var sig = GetDbSignature(turnsDb);
        if (sig.DbTime == DateTime.MinValue) return new();
        if (sig == _codexSig) return _codexCache;

        var list = new List<AiAgentSession>();
        try
        {
            using var conn = new SqliteConnection($"Data Source={turnsDb};Mode=ReadOnly;Pooling=False;");
            conn.Open();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT thread_id, MAX(started_at) FROM thread_turns WHERE status = 'inProgress' AND (completed_at IS NULL OR completed_at = '') GROUP BY thread_id LIMIT 50";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (reader.IsDBNull(0)) continue;
                    string id = reader.GetString(0);
                    var since = !reader.IsDBNull(1) && reader.GetInt64(1) is > 0 and < 253402300800 and var seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : nowUtc;
                    if (CodexThread(id) is not { } thread) continue;
                    if (thread.Log.Length > 0) _codexLogs[$"codex:{id}"] = thread.Log;
                    list.Add(new AiAgentSession($"codex:{id}", "codex", "Codex", thread.Project, "Working", AiAgentState.Working, since) { Title = thread.Title });
                }
            }
            foreach (var before in _codexCache.Where(s => s.IsActive && list.All(now => now.SessionId != s.SessionId)).ToList())
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT status FROM thread_turns WHERE thread_id = $id ORDER BY rollout_ordinal DESC LIMIT 1";
                cmd.Parameters.AddWithValue("$id", before.SessionId["codex:".Length..]);
                var (state, detail) = (cmd.ExecuteScalar() as string) switch
                {
                    "completed" => (AiAgentState.Idle, "Finished"),
                    "failed" => (AiAgentState.Failed, "ended with an error"),
                    _ => (AiAgentState.Stopped, "Stopped"),
                };
                list.Add(before with { State = state, Detail = detail });
            }
        }
        catch (Exception) { return _codexCache; }   // busy or changed: what was known stays, and the next check reads again
        _codexSig = sig;
        _codexCache = list;
        return list;
    }

    // The database lists a command only once it is done; the session log has it from the start, so it is looked at on every check.
    private AiAgentSession WithCodexStep(AiAgentSession session)
    {
        if (!_codexLogs.TryGetValue(session.SessionId, out var path)) return session;
        if (session.State == AiAgentState.Working && FileOf(path) is { } info)
            return session with { Step = AiAgentSteps.OfCodex(ReadTailCached(path, info.LastWriteTimeUtc, info.Length, CodexTailBytes)) };
        _codexLogs.Remove(session.SessionId);
        _tailCache.Remove(path);
        return session;
    }

    // The project, title and log of a Codex thread; null for the helper sessions Codex starts by itself.
    private (string Project, string Title, string Log)? CodexThread(string id)
    {
        try
        {
            string? db = Directory.EnumerateFiles(_codexDir, "state_*.sqlite").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (db is null) return ("", "", "");
            using var conn = new SqliteConnection($"Data Source={db};Mode=ReadOnly;Pooling=False;");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT source, cwd, title, rollout_path FROM threads WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return ("", "", "");
            if (reader.GetString(0).Contains("subagent", StringComparison.Ordinal)) return null;
            return (ProjectName(reader.GetString(1)), reader.GetString(2), reader.IsDBNull(3) ? "" : reader.GetString(3));
        }
        catch (Exception) { return ("", "", ""); }
    }

    private static string ProjectName(string? folder) =>
        string.IsNullOrWhiteSpace(folder) ? "" : AiProjectAttribution.ShortProjectName(folder);

    private static string? ReadTail(string path, int maxBytes)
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

    private string? ReadTailCached(string path, DateTime lastWriteUtc, long length, int maxBytes)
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

    // Every recently written transcript is its own session. Following only the newest one reported a "finished" each time two busy
    // sessions took turns writing.
    private List<AiAgentSession> ScanAntigravity(DateTimeOffset nowUtc)
    {
        var list = new List<AiAgentSession>();
        foreach (var path in _antigravityCandidates.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            if (FileOf(path) is not { } info) { Forget(path); continue; }
            var written = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
            string? tail = ReadTailCached(path, info.LastWriteTimeUtc, info.Length, AntigravityTailBytes);
            bool known = _antigravityStates.TryGetValue(path, out var before);
            // Nothing readable in the tail: what was known stays.
            if ((AiAgentTransitionPolicy.ClassifyAntigravityTail(tail, nowUtc - written) ?? (known ? before.State : null)) is not { } state) continue;
            bool active = state is AiAgentState.Working or AiAgentState.WaitingForInput;
            if (!active && nowUtc - written > ActiveFileKeepWindow && (!known || before.State == state)) { Forget(path); continue; }
            var since = known && before.State is AiAgentState.Working or AiAgentState.WaitingForInput ? before.Since : written;
            _antigravityStates[path] = (state, since);
            // Each conversation is in <id>/.system_generated/logs, so the folder is not a project name.
            list.Add(new AiAgentSession($"antigravity:{path}", "antigravity", "Antigravity", "", DetailOf(state), state, since)
            {
                Step = state == AiAgentState.Working ? AiAgentSteps.OfAntigravity(tail) : AiAgentStep.Unknown,
            });
        }
        return list;

        void Forget(string path)
        {
            _antigravityCandidates.TryRemove(path, out _);
            _antigravityStates.Remove(path);
            _tailCache.Remove(path);
        }
    }

    private static string DetailOf(AiAgentState state) => state switch
    {
        AiAgentState.Working => "Working",
        AiAgentState.Background => "Background job running",
        AiAgentState.WaitingForInput => "Waiting for input",
        AiAgentState.Failed => "ended with an error",
        AiAgentState.Stopped => "Stopped",
        _ => "Finished",
    };

    private static FileInfo? FileOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>One Claude Code log and how far it was read.</summary>
    private sealed class ClaudeLog(DateTimeOffset firstSeen)
    {
        public ClaudeTranscript Transcript { get; private set; } = new();
        public DateTimeOffset FirstSeen { get; } = firstSeen;
        public AiAgentState? LastState { get; set; }
        private long _read = -1;

        /// <summary>Reads the complete lines written since the last call; the first time only the end of a long log.</summary>
        public void ReadNew(string path, long length)
        {
            if (length < _read) { Transcript = new(); _read = -1; }   // replaced by a shorter file
            if (length == _read) return;
            bool skipPart = false;
            long from = _read;
            if (_read < 0 ? length > ClaudeFirstReadBytes : length - _read > ClaudeCatchUpBytes)
            {
                from = length - ClaudeFirstReadBytes;
                skipPart = true;   // it starts in the middle of a line
            }
            from = Math.Max(0, from);
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                stream.Seek(from, SeekOrigin.Begin);
                var buffer = new byte[(int)(length - from)];
                int count = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
                int start = 0;
                while (start < count && buffer.AsSpan(start, count - start).IndexOf((byte)'\n') is >= 0 and var line)
                {
                    if (!skipPart) Transcript.Read(buffer.AsMemory(start, line).TrimEnd((byte)'\r'));
                    skipPart = false;
                    start += line + 1;
                }
                if (skipPart) return;   // one line longer than all that was read: tried again when more is written
                _read = from + start;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private List<AiAgentSession> ScanClaude(DateTimeOffset nowUtc)
    {
        var statuses = ReadClaudeStatuses();
        // A session that is busy without writing (a long command) when MochiDock starts.
        foreach (var (id, status) in statuses)
        {
            if (status.Status is not (ClaudeSessionStatus.Busy or ClaudeSessionStatus.Waiting) || _claudeWithoutLog.Contains(id) ||
                _claudeCandidates.Keys.Any(p => IsLogOf(p, id))) continue;
            if (FindClaudeLog(id) is { } found) RecordCandidate(_claudeCandidates, found);
            else _claudeWithoutLog.Add(id);   // the watcher reports it once there is one
        }

        var list = new List<AiAgentSession>();
        foreach (var path in _claudeCandidates.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            if (FileOf(path) is not { } info)
            {
                _claudeCandidates.TryRemove(path, out _);
                _claudeLogs.Remove(path);
                continue;
            }
            if (!_claudeLogs.TryGetValue(path, out var log)) _claudeLogs[path] = log = new ClaudeLog(nowUtc);
            log.ReadNew(path, info.Length);

            var written = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
            string id = Path.GetFileNameWithoutExtension(path);
            var live = statuses.GetValueOrDefault(id);
            if (log.Transcript.State(nowUtc, written, live.Status, live.Since) is not { } state)
            {
                if (nowUtc - written > ActiveFileKeepWindow) _claudeCandidates.TryRemove(path, out _);
                continue;
            }
            bool over = state is AiAgentState.Idle or AiAgentState.Stopped or AiAgentState.Failed;
            if (over && log.LastState == state && nowUtc - written > ActiveFileKeepWindow)
            {
                _claudeCandidates.TryRemove(path, out _);   // the log stays known, so its next line goes on from here
                continue;
            }
            log.LastState = state;

            var transcript = log.Transcript;
            string project = ProjectName(live.Folder ?? transcript.Folder);
            list.Add(new AiAgentSession(
                $"claude:{path}",
                "claude",
                "Claude Code",
                project.Length > 0 ? project : AiProjectAttribution.ShortProjectName(info.Directory?.Name),
                state == AiAgentState.Failed && transcript.HitUsageLimit ? "usage limit reached" : DetailOf(state),
                state,
                transcript.TurnStartedAt ?? (live.Status == ClaudeSessionStatus.Busy ? live.Since : null) ?? log.FirstSeen)
            {
                Title = transcript.Title ?? "", ProcessId = live.ProcessId, Step = state == AiAgentState.Working ? transcript.Step : AiAgentStep.Unknown,
            });
        }

        foreach (var path in _claudeLogs.Keys.Where(p => !_claudeCandidates.ContainsKey(p)).ToList())
            if (FileOf(path) is not { } old || nowUtc.UtcDateTime - old.LastWriteTimeUtc > ForgetLogAfter) _claudeLogs.Remove(path);
        return list;
    }

    private static bool IsLogOf(string path, string sessionId) =>
        string.Equals(Path.GetFileNameWithoutExtension(path), sessionId, StringComparison.OrdinalIgnoreCase);

    private string? FindClaudeLog(string sessionId)
    {
        try
        {
            return Directory.Exists(_claudeProjectsDir)
                ? Directory.EnumerateDirectories(_claudeProjectsDir).Select(d => Path.Combine(d, sessionId + ".jsonl")).FirstOrDefault(File.Exists)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // What every running Claude Code says about itself. One that crashed leaves its file behind, so the process must still exist.
    private Dictionary<string, (ClaudeSessionStatus Status, DateTimeOffset? Since, string? Folder, int? ProcessId)> ReadClaudeStatuses()
    {
        var result = new Dictionary<string, (ClaudeSessionStatus, DateTimeOffset?, string?, int?)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!Directory.Exists(_claudeSessionsDir)) return result;
            foreach (var file in Directory.EnumerateFiles(_claudeSessionsDir, "*.json"))
            {
                try
                {
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var doc = JsonDocument.Parse(stream);
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object ||
                        !root.TryGetProperty("sessionId", out var idElement) || idElement.GetString() is not { Length: > 0 } id ||
                        id.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                        !root.TryGetProperty("pid", out var pid) || !pid.TryGetInt32(out int process) || !IsRunning(process)) continue;
                    var status = ClaudeTranscript.ParseStatus(root.TryGetProperty("status", out var s) ? s.GetString() : null);
                    var since = root.TryGetProperty("statusUpdatedAt", out var at) && at.TryGetInt64(out long ms) && ms is > 0 and < 253402300800000
                        ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : (DateTimeOffset?)null;
                    result[id] = (status, since, root.TryGetProperty("cwd", out var cwd) ? cwd.GetString() : null, process);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return result;
    }

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return true;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }
}
