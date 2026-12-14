using System.Diagnostics;
using System.IO;
using System.Text.Json;
using MochiDock.Models;
using Microsoft.Data.Sqlite;

namespace MochiDock.Services;

public class MailspringMailService : IMailService
{
    public string ServiceName => "Mailspring";
    public bool IsAvailable => File.Exists(_dbPath);

    public event Action<EmailNotification>? EmailReceived;

    private readonly string _dbPath;
    private readonly string _configPath;
    private readonly Dictionary<string, string> _accountMap = new(); // accountId -> emailAddress
    private readonly HashSet<string> _seenIds = new(StringComparer.Ordinal);
    private readonly Queue<string> _seenOrder = new();
    private const int MaxSeenIds = 512;
    private readonly object _lifecycleGate = new();
    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private long _lastMaxDate;
    private string _lastMaxId = "";
    private bool _initialized;

    public MailspringMailService()
        : this(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mailspring", "edgehill.db"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mailspring", "config.json"))
    {
    }

    public MailspringMailService(string dbPath, string configPath)
    {
        _dbPath = dbPath;
        _configPath = configPath;
    }

    public void Start()
    {
        if (!IsAvailable) return;
        lock (_lifecycleGate)
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _pollTask = Task.Run(() => PollLoopAsync(token), token);
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        lock (_lifecycleGate)
        {
            cts = _cts;
            _cts = null;
            _pollTask = null;
        }
        if (cts == null) return;
        try { cts.Cancel(); } catch { }
        try { cts.Dispose(); } catch { }
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        try
        {
            LoadAccountsFromConfig();
            InitLastMaxDate();
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                PollOnce();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("Mailspring", ex); }
    }

    /// <summary>Runs one poll cycle synchronously (also usable by tests against a temporary SQLite database).</summary>
    public void PollOnce()
    {
        if (!_initialized)
        {
            LoadAccountsFromConfig();
            InitLastMaxDate();
            return;
        }
        CheckNewEmails();
    }

    private void LoadAccountsFromConfig()
    {
        _accountMap.Clear();
        if (!File.Exists(_configPath)) return;

        try
        {
            using var stream = File.OpenRead(_configPath);
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;

            if (root.TryGetProperty("*", out var starProp) && starProp.TryGetProperty("accounts", out var accsProp))
            {
                foreach (var acc in accsProp.EnumerateArray())
                {
                    string id = acc.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                    string email = acc.TryGetProperty("emailAddress", out var emailProp) ? emailProp.GetString() ?? "" : "";
                    if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(email))
                    {
                        _accountMap[id] = email;
                    }
                }
            }
        }
        catch (Exception logEx) { AppLog.Warn("Mailspring", logEx); }
    }

    private void InitLastMaxDate()
    {
        try
        {
            using var con = new SqliteConnection($"Data Source={_dbPath};Mode=ReadOnly;Pooling=False;");
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "SELECT date, id FROM Message WHERE unread = 1 AND draft = 0 ORDER BY date DESC, id DESC LIMIT 1;";
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                _lastMaxDate = reader.GetInt64(0);
                _lastMaxId = reader.IsDBNull(1) ? "" : reader.GetString(1);
                RememberSeenId(_lastMaxId);
            }
            else
            {
                _lastMaxDate = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60;
                _lastMaxId = "";
            }
            _initialized = true;
        }
        catch
        {
            _lastMaxDate = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60;
            _lastMaxId = "";
        }
    }

    private bool RememberSeenId(string id)
    {
        if (string.IsNullOrEmpty(id)) return true;
        if (!_seenIds.Add(id)) return false;
        _seenOrder.Enqueue(id);
        while (_seenOrder.Count > MaxSeenIds)
            _seenIds.Remove(_seenOrder.Dequeue());
        return true;
    }

    private void CheckNewEmails()
    {
        try
        {
            using var con = new SqliteConnection($"Data Source={_dbPath};Mode=ReadOnly;Pooling=False;");
            con.Open();

            const int pageSize = 25;
            while (true)
            {
                int rows = 0;
                using var cmd = con.CreateCommand();
                cmd.CommandText = @"
                    SELECT id, accountId, subject, date, data
                    FROM Message
                    WHERE unread = 1 AND draft = 0
                      AND (date > @lastDate OR (date = @lastDate AND id > @lastId))
                    ORDER BY date ASC, id ASC
                    LIMIT @limit;";
                cmd.Parameters.AddWithValue("@lastDate", _lastMaxDate);
                cmd.Parameters.AddWithValue("@lastId", _lastMaxId);
                cmd.Parameters.AddWithValue("@limit", pageSize);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    rows++;
                    string id = reader.GetString(0);
                    string accountId = reader.IsDBNull(1) ? "" : reader.GetString(1);
                    string subject = reader.IsDBNull(2) ? "(No Subject)" : reader.GetString(2);
                    long dateUnix = reader.GetInt64(3);
                    string dataJson = reader.IsDBNull(4) ? "{}" : reader.GetString(4);

                    if (dateUnix > _lastMaxDate || (dateUnix == _lastMaxDate && string.CompareOrdinal(id, _lastMaxId) > 0))
                    {
                        _lastMaxDate = dateUnix;
                        _lastMaxId = id;
                    }

                    if (!RememberSeenId(id)) continue;

                    var (senderDisplay, snippet) = ParseMessageData(dataJson);
                    string accountEmail = _accountMap.TryGetValue(accountId, out var mappedEmail) ? mappedEmail : "Gmail";

                    var notif = new EmailNotification
                    {
                        MessageId = id,
                        Sender = senderDisplay,
                        Subject = string.IsNullOrWhiteSpace(subject) ? "(No Subject)" : subject,
                        BodyPreview = snippet,
                        AccountEmail = accountEmail,
                        FolderName = accountEmail,
                        ClientSource = "Mailspring",
                        ReceivedTime = DateTimeOffset.FromUnixTimeSeconds(dateUnix).LocalDateTime,
                        ExtractedVerificationCode = Helpers.CodeDetectionHelper.ExtractVerificationCode(subject, snippet, DateTimeOffset.FromUnixTimeSeconds(dateUnix).LocalDateTime)
                    };

                    EmailReceived?.Invoke(notif);
                }

                if (rows < pageSize) break;
            }
        }
        catch (Exception logEx) { AppLog.Warn("Mailspring", logEx); }
    }

    private static (string Sender, string Snippet) ParseMessageData(string json)
    {
        string sender = "Unknown Sender";
        string snippet = "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("from", out var fromArr) && fromArr.GetArrayLength() > 0)
            {
                var first = fromArr[0];
                string name = first.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                string email = first.TryGetProperty("email", out var e) ? e.GetString() ?? "" : "";

                if (!string.IsNullOrWhiteSpace(name)) sender = name;
                else if (!string.IsNullOrWhiteSpace(email)) sender = email;
            }
            if (doc.RootElement.TryGetProperty("snippet", out var s))
                snippet = s.GetString() ?? "";
        }
        catch (Exception logEx) { AppLog.Warn("Mailspring", logEx); }
        return (sender, snippet);
    }

    public void OpenEmail(EmailNotification email)
    {
        try
        {
            string localExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mailspring", "mailspring.exe");
            if (File.Exists(localExe))
            {
                // The per-user install folder is writable without elevation: never run it with MochiDock's Administrator token.
                if (DeElevatedProcessLauncher.IsElevated())
                {
                    using var _ = DeElevatedProcessLauncher.LaunchDeElevated(localExe, "");
                }
                else
                {
                    Process.Start(new ProcessStartInfo(localExe) { UseShellExecute = true });
                }
            }
            else
            {
                ShellLauncher.OpenUri("mailspring://");
            }
        }
        catch (Exception logEx) { AppLog.Warn("Mailspring", logEx); }
    }

    public void MarkAsRead(EmailNotification email)
    {
        // Marking read in Mailspring happens via its sync engine or when opening the client
    }

    // Mailspring's database is opened read only, so MochiDock cannot mark its mail read.
    public bool CanMarkAsRead(EmailNotification email) => false;
}
