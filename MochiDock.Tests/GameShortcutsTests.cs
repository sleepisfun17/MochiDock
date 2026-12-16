using MochiDock.Core;

public class GameShortcutsTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 20, 0, 0);

    [Fact]
    public void OnlyFullPathsToProgramsAndShortcutsAreKept()
    {
        Assert.True(GameShortcuts.IsLaunchable(@"D:\Games\a.exe"));
        Assert.True(GameShortcuts.IsLaunchable(@"C:\x\Game.URL"));
        Assert.False(GameShortcuts.IsLaunchable(@"a.exe"));
        Assert.False(GameShortcuts.IsLaunchable(@"D:\Games\a.bat"));
        var kept = GameShortcuts.Normalize(new[] { new GameShortcut { Path = @"D:\Games\Biped2.exe" }, null, new GameShortcut { Path = "x" } });
        Assert.Equal("Biped2", Assert.Single(kept).Name);
    }

    [Fact]
    public void ACustomIconSurvivesNormalizing()
    {
        var kept = GameShortcuts.Normalize(new[] { new GameShortcut { Path = @"D:\Games\a.exe", IconPath = @" D:\icons\a.png " } });
        Assert.Equal(@"D:\icons\a.png", Assert.Single(kept).IconPath);
    }

    [Fact]
    public void AnInternetShortcutNamesItsIconFile()
    {
        Assert.Equal(@"C:\Steam\games\x.ico", GameShortcuts.UrlIconFile(new[] { "[InternetShortcut]", "URL=steam://rungameid/1", @"IconFile=C:\Steam\games\x.ico", "IconIndex=0" }));
        Assert.Null(GameShortcuts.UrlIconFile(new[] { "[InternetShortcut]", "IconFile=" }));
    }

    [Fact]
    public void StatsAddUpEveryNameOfTheGame()
    {
        var ledger = new GamePlaytimeLedger();
        ledger.Add("VALORANT  ", Now.AddHours(-1), Now);
        ledger.Add("valorant-win64-shipping", Now.AddDays(-10), Now.AddDays(-10).AddHours(2));
        ledger.Add("Other", Now.AddHours(-3), Now);
        var stats = GameShortcuts.Stats(ledger, GameShortcuts.Names(RiotGame.Valorant), Now, mondayFirst: true);
        Assert.Equal(3600, stats.Today);
        Assert.Equal(3600, stats.Week);
        Assert.Equal(10800, stats.Month);
        Assert.Equal(10800, stats.AllTime);
        Assert.Equal(Now.Date, stats.LastPlayed);
        Assert.Equal(GameShortcuts.ChartDays, stats.Daily.Count);
        Assert.Equal(7200, stats.Daily[^11]);
    }

    [Fact]
    public void AllTimeOutlivesThePrunedDays()
    {
        var ledger = new GamePlaytimeLedger();
        ledger.Add("Biped2", Now.AddDays(-200), Now.AddDays(-200).AddHours(1));
        ledger.Prune(Now);
        var stats = GameShortcuts.Stats(ledger, new[] { "biped2" }, Now, mondayFirst: true);
        Assert.Equal(0, stats.Month);
        Assert.Equal(3600, stats.AllTime);
        Assert.Equal(Now.Date.AddDays(-200), stats.LastPlayed);
    }

    [Fact]
    public void HistoryFromBeforeTheTotalsIsCountedOnce()
    {
        var old = new GamePlaytimeLedger { Games = new() { ["VALORANT"] = new() { ["2026-12-01"] = 500, ["2026-12-02"] = 700 } } };
        old.Backfill();
        old.Backfill();
        Assert.Equal(1200, old.Lifetime["valorant"]);
        Assert.Equal("2026-12-02", old.LastPlayed["VALORANT"]);
    }
}
