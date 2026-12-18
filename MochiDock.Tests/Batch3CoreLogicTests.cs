using System.IO;
using System.Net;
using System.Net.Http;
using Microsoft.Data.Sqlite;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using Xunit;

namespace MochiDock.Tests;

public class Batch3CoreLogicTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mochidock-batch3-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void WhatsAppDraftStoreIsolatesDraftsByDeviceAndChat()
    {
        var store = new WhatsAppDraftStore();
        store.Set("dev1", "111@s.whatsapp.net", "hello dev1");
        store.Set("dev2", "111@c.us", "hello dev2");
        store.Set("dev1", "222@s.whatsapp.net", "other chat");

        Assert.Equal("hello dev1", store.Get("dev1", "111@s.whatsapp.net"));
        Assert.Equal("hello dev2", store.Get("dev2", "111@s.whatsapp.net"));
        Assert.Equal("other chat", store.Get("dev1", "222@s.whatsapp.net"));

        store.Clear("dev1", "111@s.whatsapp.net");
        Assert.Equal("", store.Get("dev1", "111@s.whatsapp.net"));
        Assert.Equal("hello dev2", store.Get("dev2", "111@s.whatsapp.net"));
    }

    [Fact]
    public void PrayerTimesServiceClearLocationClearsPreviousCity()
    {
        var service = new PrayerTimesService(cachePath: Path.Combine(_dir, "prayer.json"));
        service.SetCoordinates(35.68, 139.76, "Tokyo", "Tokyo");
        Assert.NotNull(service.Location);

        service.ClearLocation();
        Assert.Null(service.Location);
    }

    [Fact]
    public void WeatherServiceDistinguishesTimeoutsFromCallerCancellationAndViewModelClearsStaleCity()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj")))
            dir = dir.Parent;
        string root = dir!.FullName;

        string weatherSource = File.ReadAllText(Path.Combine(root, "MochiDock", "Services", "WeatherService.cs"));
        Assert.Contains("catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)", weatherSource);
        Assert.DoesNotContain("catch (OperationCanceledException) { throw; }", weatherSource);

        string vmSource = File.ReadAllText(Path.Combine(root, "MochiDock", "ViewModels", "MainViewModel.Weather.cs"));
        Assert.Contains("if (cityChanged) WeatherInfo = null;", vmSource);
        Assert.Contains("if (!string.Equals(city, activeCity, StringComparison.OrdinalIgnoreCase)) return;", vmSource);
    }

    sealed class TimeoutAladhanHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host.Contains("open-meteo", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"timezone":"Asia/Tokyo"}""")
                });
            }
            throw new TaskCanceledException("Simulated Aladhan timeout");
        }
    }

    [Fact]
    public async Task PrayerTimesServiceFallsBackOfflineOnHttpTimeoutAndRethrowsOnCancel()
    {
        using var http = new HttpClient(new TimeoutAladhanHandler());
        var service = new PrayerTimesService(http, () => DateTimeOffset.Parse("2026-11-10T03:00:00Z"), Path.Combine(_dir, "prayer.json"));
        service.SetCoordinates(35.6895, 139.6917, "Tokyo", "Tokyo");

        var schedule = await service.FetchOrCalculateScheduleAsync(DateTime.UtcNow, "MWL", CancellationToken.None);
        Assert.Equal("Offline calculation", schedule.Source);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.FetchOrCalculateScheduleAsync(DateTime.UtcNow, "MWL", cts.Token));
    }

    [Fact]
    public void MailspringPollingDeliversBurstOfSameTimestampMessagesWithoutLoss()
    {
        Directory.CreateDirectory(_dir);
        string dbPath = Path.Combine(_dir, "edgehill.db");
        string configPath = Path.Combine(_dir, "config.json");
        File.WriteAllText(configPath, """{"*":{"accounts":[{"id":"acc1","emailAddress":"me@example.com"}]}}""");

        using (var con = new SqliteConnection($"Data Source={dbPath};Pooling=False;"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "CREATE TABLE Message (id TEXT PRIMARY KEY, accountId TEXT, subject TEXT, date INTEGER, data TEXT, unread INTEGER, draft INTEGER);";
            cmd.ExecuteNonQuery();

            // Pre-existing unread message (must be suppressed at startup)
            cmd.CommandText = "INSERT INTO Message VALUES ('msg-00', 'acc1', 'Old', 1000, '{\"from\":[{\"name\":\"Old\"}],\"snippet\":\"old\"}', 1, 0);";
            cmd.ExecuteNonQuery();
        }

        var service = new MailspringMailService(dbPath, configPath);
        var received = new List<EmailNotification>();
        service.EmailReceived += received.Add;

        // First poll initializes baseline
        service.PollOnce();
        Assert.Empty(received);

        // Insert 10 unread messages sharing the exact same Unix timestamp 2000
        using (var con = new SqliteConnection($"Data Source={dbPath};Pooling=False;"))
        {
            con.Open();
            for (int i = 1; i <= 10; i++)
            {
                using var cmd = con.CreateCommand();
                cmd.CommandText = $"INSERT INTO Message VALUES ('msg-{i:D2}', 'acc1', 'Sub {i}', 2000, '{{\"from\":[{{\"name\":\"Sender {i}\"}}],\"snippet\":\"Body {i}\"}}', 1, 0);";
                cmd.ExecuteNonQuery();
            }
        }

        service.PollOnce();
        Assert.Equal(10, received.Count);
        Assert.Equal(Enumerable.Range(1, 10).Select(i => $"msg-{i:D2}"), received.Select(m => m.MessageId));

        // Polling again emits zero duplicates
        service.PollOnce();
        Assert.Equal(10, received.Count);
    }
}
