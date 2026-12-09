using System.Text.Json;
using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class NetworkUsageLedgerTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Fact]
    public void TotalsSplitAcrossMonthAndYearBoundaries()
    {
        var l = new NetworkUsageLedger();
        l.Add(D(2025, 12, 31), 100, 10);
        l.Add(D(2026, 1, 1), 200, 20);
        l.Add(D(2026, 11, 30), 300, 30);
        l.Add(D(2026, 12, 1), 400, 40);
        l.Add(D(2026, 12, 9), 500, 50);
        var today = D(2026, 12, 9);
        Assert.Equal(new NetworkUsageTotal(500, 50), l.Today(today));
        Assert.Equal(new NetworkUsageTotal(900, 90), l.Month(today));
        Assert.Equal(new NetworkUsageTotal(1400, 140), l.Year(today));
        Assert.Equal(new NetworkUsageTotal(1500, 150), l.AllTime());
        Assert.Equal(new NetworkUsageTotal(200, 20), l.Month(D(2026, 1, 20)));
        Assert.Equal(D(2025, 12, 31), l.Since);
    }

    [Fact]
    public void FirstReadingIsABaselineAndGapsAreCounted()
    {
        var l = new NetworkUsageLedger();
        var day = D(2026, 12, 9);
        Assert.Equal(NetworkUsageObservation.Baseline, l.Observe("eth", 1000, 100, T0, day));
        Assert.Equal(NetworkUsageObservation.Counted, l.Observe("eth", 1500, 150, T0.AddSeconds(1), day));
        // A long pause (locked, screen off) with the same adapter: the whole gap is added.
        Assert.Equal(NetworkUsageObservation.Counted, l.Observe("eth", 9_000, 900, T0.AddHours(2), day));
        Assert.Equal(new NetworkUsageTotal(8_000, 800), l.Today(day));
    }

    [Fact]
    public void NewBootOrAdapterTakesANewBaseline()
    {
        var l = new NetworkUsageLedger();
        var day = D(2026, 12, 9);
        l.Observe("eth", 5000, 500, T0, day);
        l.Observe("eth", 6000, 600, T0.AddSeconds(1), day);
        Assert.Equal(NetworkUsageObservation.Baseline, l.Observe("eth", 10, 5, T0.AddSeconds(2), day));     // counters went down: reboot
        Assert.Equal(NetworkUsageObservation.Baseline, l.Observe("wifi", 99_999, 99_999, T0.AddSeconds(3), day));   // another adapter
        Assert.Equal(new NetworkUsageTotal(1000, 100), l.Today(day));
        l.ResetBaseline();
        Assert.Equal(NetworkUsageObservation.Baseline, l.Observe("wifi", 100_000, 100_000, T0.AddSeconds(4), day));
        Assert.Equal(new NetworkUsageTotal(1000, 100), l.Today(day));
    }

    [Fact]
    public void ImpossibleDifferencesAreRejected()
    {
        var l = new NetworkUsageLedger();
        var day = D(2026, 12, 9);
        double max = NetworkRateGuard.MaxBytesPerSecond(1_000_000_000)!.Value;
        l.Observe("eth", 0, 0, T0, day, max);
        Assert.Equal(NetworkUsageObservation.Rejected, l.Observe("eth", 400_000_000, 0, T0.AddSeconds(1), day, max));
        Assert.Equal(NetworkUsageObservation.Counted, l.Observe("eth", 450_000_000, 0, T0.AddSeconds(2), day, max));
        Assert.Equal(50_000_000, l.Today(day).Received);
        // Over a long gap the same bytes are plausible.
        Assert.Equal(NetworkUsageObservation.Counted, l.Observe("eth", 4_450_000_000, 0, T0.AddSeconds(100), day, max));
    }

    [Fact]
    public void LedgerRoundTripsThroughJsonAndSkipsBadRows()
    {
        var l = new NetworkUsageLedger();
        l.Add(D(2026, 12, 9), 5, 6);
        string json = JsonSerializer.Serialize(l.Days);
        Assert.Contains("\"d\":\"2026-12-09\"", json);
        var back = new NetworkUsageLedger(JsonSerializer.Deserialize<List<NetworkUsageDay>>(json));
        Assert.Equal(new NetworkUsageTotal(5, 6), back.AllTime());
        var rough = new NetworkUsageLedger(new[] { new NetworkUsageDay { D = "garbage", Rx = 1 }, new NetworkUsageDay { D = "2026-01-01", Rx = -5 } });
        Assert.Equal(0, rough.Count);
        Assert.Null(rough.Since);
    }
}

public class NetworkUsageStoreTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "MochiDock.Tests", "usage-" + Guid.NewGuid().ToString("N"));
    string FilePath => Path.Combine(folder, "NetworkUsage.json");
    public NetworkUsageStoreTests() => Directory.CreateDirectory(folder);
    public void Dispose() { try { Directory.Delete(folder, true); } catch (IOException) { } }

    [Fact]
    public async Task SavesAndReloadsTotals()
    {
        var store = new MochiDock.Services.NetworkUsageService(FilePath);
        store.Observe("eth", 1000, 100);
        store.Observe("eth", 3000, 300);
        await store.FlushAsync();
        var reloaded = new MochiDock.Services.NetworkUsageService(FilePath);
        Assert.Equal(new NetworkUsageTotal(2000, 200), reloaded.Read(l => l.AllTime()));
        reloaded.Clear();
        await reloaded.FlushAsync();
        Assert.Equal(0, new MochiDock.Services.NetworkUsageService(FilePath).Read(l => l.Count));
    }

    [Fact]
    public void AMissingFileStartsEmpty()
    {
        var store = new MochiDock.Services.NetworkUsageService(FilePath);
        Assert.Equal(0, store.Read(l => l.Count));
        Assert.Null(store.Read(l => l.Since));
    }

    [Fact]
    public void AnUnreadableFileStartsEmpty()
    {
        File.WriteAllText(FilePath, "{ not json");
        Assert.Equal(0, new MochiDock.Services.NetworkUsageService(FilePath).Read(l => l.Count));
    }

    [Fact]
    public async Task ARestartTakesANewBaselineAndAddsNothing()
    {
        var store = new MochiDock.Services.NetworkUsageService(FilePath);
        store.Observe("eth", 1000, 100);
        store.Observe("eth", 2000, 200);
        await store.FlushAsync();
        var restarted = new MochiDock.Services.NetworkUsageService(FilePath);
        Assert.Equal(NetworkUsageObservation.Baseline, restarted.Observe("eth", 9_000_000, 900_000));
        Assert.Equal(new NetworkUsageTotal(1000, 100), restarted.Read(l => l.AllTime()));
    }
}
