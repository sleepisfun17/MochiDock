using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Tests;

public sealed class DayLogTests
{
    private static readonly DateTime Day = new(2026, 12, 23), Now = new(2027, 1, 2, 9, 12, 34, 567, DateTimeKind.Local);

    [Fact]
    public void ALineGetsTheTimeItIsNowOnTheChosenDay()
    {
        var data = new DayLogData();
        var second = DayLog.Write(data, Day, "  Sent the report \r\nand the list ", Now)!;
        var first = DayLog.Write(data, Day, "Fixed the printer", Now.AddHours(-1))!;
        Assert.Equal((new DateTime(2026, 12, 23, 9, 12, 34), DateTimeKind.Unspecified, "Sent the report \nand the list"), (second.At, second.At.Kind, second.Text));
        Assert.Equal([first, second], DayLog.On(data, Day));
        Assert.Null(DayLog.Write(data, Day, " \n ", Now));
        Assert.Equal(DayLog.MaxLength, DayLog.Write(data, Day.AddDays(1), new string('a', 3000), Now)!.Text.Length);

        // A change keeps the line's place and time; a deleted one comes back as it was.
        DayLog.Put(data, Day, first with { Text = "Fixed it" });
        Assert.Equal(["Fixed it", second.Text], DayLog.On(data, Day).Select(e => e.Text));
        Assert.True(DayLog.Remove(data, Day, second.Id));
        Assert.False(DayLog.Remove(data, Day, second.Id));
        DayLog.Put(data, Day, second);
        Assert.Equal(2, DayLog.On(data, Day).Count);
        DayLog.Remove(data, Day, first.Id); DayLog.Remove(data, Day, second.Id);
        Assert.Equal("2026-12-24", Assert.Single(data.Days).Key);
    }

    [Fact]
    public void MarkdownIsWhatThePhoneWrites()
    {
        DayLogEntry[] lines = [new("a", Day.AddHours(9), "One\nmore"), new("b", Day.AddHours(14.5), "Two")];
        Assert.Equal("# 2026-12-23\n\n## Done\n- [x] Water the plants\n\n## Log\n- 09:00 One\n  more\n- 14:30 Two\n", DayLog.Markdown(Day, lines, ["Water the plants"]));
        Assert.Equal("# 2026-12-23\n", DayLog.Markdown(Day, [], []));
    }

    [Fact]
    public void LinesFromThePhoneAreRead()
    {
        const string id = "0123456789abcdef0123456789abcdef", key = "DayLog/2026-12-23/" + id;
        var data = new DayLogData();
        foreach (string value in new[] { """{"At":"2026-12-23T09:12:00","Text":"会議 \u2014 done"}""", """{"Text":"会議 — done","At":"2026-12-23T09:12:00.5","Mood":"good"}""" })
        {
            Assert.True(DayLog.Usable(key, value));
            DayLog.Set(data, key, value);
            Assert.Equal((id, "会議 — done"), (Assert.Single(DayLog.On(data, Day)).Id, DayLog.On(data, Day)[0].Text));
        }
        var flat = Assert.Single(DayLog.Flatten(data));
        Assert.Equal((key, LinkRecords.DayLog), (flat.Key, LinkGroups.Of(flat.Key)));
        Assert.Contains("\"2026-12-23T09:12:00.5\"", flat.Value);
        var copy = new DayLogData();
        DayLog.Set(copy, flat.Key, flat.Value);
        Assert.Equal(DayLog.On(data, Day), DayLog.On(copy, Day));
        DayLog.Set(data, key, null);
        Assert.Empty(data.Days);

        const string good = """{"At":"2026-12-23T09:12:00","Text":"x"}""";
        foreach (var (k, v) in new[] { ("DayLog/someday/a", good), ("DayLog/2026-12-23", good), ("DayLog/2026-12-23/", good), ("DayLog/2026-12-23/a/b", good), (key, "\"x\""), (key, "{"), (key, "null"),
            (key, """{"At":"soon","Text":"x"}"""), (key, """{"At":"2026-12-23T09:12:00","Text":" "}"""), (key, """{"At":"2026-12-23T09:12:00"}"""), (key, """{"At":5,"Text":"x"}""") })
            Assert.False(DayLog.Usable(k, v), k + " " + v);
    }

    [Fact]
    public void TheLogSurvivesARestartAndADamagedFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "MochiDock.DayLog." + Guid.NewGuid().ToString("N"), "day-log.json");
        try
        {
            var service = new DayLogService(path);
            var line = DayLog.Write(service.Data, Day, "Fixed the printer", Now)!;
            service.Save();
            Assert.Equal(line, Assert.Single(DayLog.On(new DayLogService(path).Data, Day)));
            File.WriteAllText(path, """{"Days":{"soon":[{"Id":"a","At":"2026-12-23T09:00:00","Text":"x"}],"2026-12-21":null,"2026-12-22":[null,{"Id":"","At":"2026-12-22T09:00:00","Text":"x"},{"Id":"b","At":"2026-12-22T09:00:00"}],"2026-12-23":[{"Id":"c","At":"2026-12-23T10:00:00","Text":"two"},{"Id":"d","At":"2026-12-23T09:00:00","Text":"one"},{"Id":"d","At":"2026-12-23T09:00:00","Text":"again"}]}}""");
            var data = new DayLogService(path).Data;
            Assert.Equal("2026-12-23", Assert.Single(data.Days).Key);
            Assert.Equal(["one", "two"], DayLog.On(data, Day).Select(e => e.Text));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }
}
