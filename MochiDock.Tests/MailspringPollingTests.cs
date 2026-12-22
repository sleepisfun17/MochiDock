using Microsoft.Data.Sqlite;
using MochiDock.Services;

namespace MochiDock.Tests;

public sealed class MailspringPollingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"mochidock-mail-{Guid.NewGuid():N}");
    private readonly SqliteConnection _db;

    private string DbPath => Path.Combine(_dir, "edgehill.db");
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public MailspringPollingTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new SqliteConnection($"Data Source={DbPath};Pooling=False;");
        _db.Open();
        Run("PRAGMA journal_mode=WAL");
        Run("CREATE TABLE Message(id TEXT PRIMARY KEY, accountId TEXT, subject TEXT, date INTEGER, data TEXT, unread INTEGER, draft INTEGER)");
        Run("CREATE INDEX MessageListDateIndex ON Message(accountId, date DESC)");
    }

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_dir, true);
    }

    private void Run(string sql)
    {
        using var command = _db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private void Mail(string id, string account, long date) =>
        Run($"INSERT INTO Message VALUES('{id}','{account}','s',{date},'{{}}',1,0)");

    private void Accounts(params string[] ids) => File.WriteAllText(ConfigPath,
        "{\"*\":{\"accounts\":[" + string.Join(",", ids.Select(id => $"{{\"id\":\"{id}\",\"emailAddress\":\"{id}@example.com\"}}")) + "]}}");

    private (MailspringMailService Service, List<string> Received) Start()
    {
        var service = new MailspringMailService(DbPath, ConfigPath);
        var received = new List<string>();
        service.EmailReceived += m => received.Add(m.MessageId);
        service.PollOnce();
        return (service, received);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AccountAddedAfterStart_IsPolled(bool hasConfig)
    {
        if (hasConfig) Accounts("a1");
        Mail("m0", "a1", 1000);
        var (service, received) = Start();

        if (hasConfig) Accounts("a1", "b2");
        Mail("old", "b2", 900);   // history imported by the new account's first sync
        Mail("n1", "b2", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        service.PollOnce();

        Assert.Equal(new[] { "n1" }, received);
    }

    [Fact]
    public void AccountThatSyncsLate_IsNotMeasuredAgainstAnotherAccountsNewerMail()
    {
        Accounts("a1", "b2");
        Mail("a0", "a1", 1000);
        Mail("b0", "b2", 1000);
        var (service, received) = Start();

        Mail("a-new", "a1", 5000);
        service.PollOnce();
        Mail("b-late", "b2", 3000);
        service.PollOnce();

        Assert.Equal(new[] { "a-new", "b-late" }, received);
    }

    [Fact]
    public void LargeBatch_IsDeliveredInFull_OldestFirst()
    {
        Accounts("a1");
        Mail("m0", "a1", 1000);
        var (service, received) = Start();

        for (int i = 0; i < 80; i++) Mail($"k{i:00}", "a1", 2000 + i);
        service.PollOnce();
        service.PollOnce();

        Assert.Equal(Enumerable.Range(0, 80).Select(i => $"k{i:00}"), received);
    }
}
