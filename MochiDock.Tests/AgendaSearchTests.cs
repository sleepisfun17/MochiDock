using MochiDock.Core;

public class AgendaSearchTests
{
    static readonly DateTime Today = new(2026, 12, 22);

    [Theory]
    [InlineData("call ana", true)]
    [InlineData("ANA call", true)]
    [InlineData("cafe", true)]
    [InlineData("ana bob", false)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public void EveryWordMustBeInSomeField(string? query, bool found) =>
        Assert.Equal(found, AgendaSearch.Matches(query, "Call Budi", null, "Ana at the Café"));

    [Fact]
    public void NearestComesFirstAndARepeatingEventIsNotListedEveryTime()
    {
        AgendaSearchHit<string> Hit(string name, int? days, string? series = null) => new(name, days is { } d ? Today.AddDays(d) : null, series);
        var hits = new[] { Hit("far", 30), Hit("old", -20), Hit("recent", -1), Hit("today", 0), Hit("undated", null) }
            .Concat(Enumerable.Range(-3, 8).Select(w => Hit("standup" + w, w * 7 + 1, "Standup")));
        Assert.Equal("undated,today,standup0,standup1,far,recent,standup-1,old", string.Join(",", AgendaSearch.Order(hits, Today).Select(h => h.Item)));
    }
}

public class TaskNoteTests
{
    [Theory]
    [InlineData("see https://a.example/x, then (www.b.example/y).", "https://a.example/x|https://www.b.example/y")]
    [InlineData("https://a.example/c_(d) https://a.example/c_(d)", "https://a.example/c_(d)")]
    [InlineData("file:///c:/x javascript:alert(1) http://localhost a.example", "")]
    [InlineData(null, "")]
    public void LinksAreWebAddressesOnly(string? note, string links) => Assert.Equal(links, string.Join("|", TaskNote.Links(note)));

    [Fact]
    public void AnEmptyNoteIsNoNoteAndALongOneIsCut()
    {
        Assert.Null(TaskNote.Clean(" \r\n "));
        Assert.Equal(TaskNote.MaxLength, TaskNote.Clean(new string('x', 5000))!.Length);
        Assert.Equal("a.example/x", TaskNote.LinkName("https://www.a.example/x"));
    }
}
