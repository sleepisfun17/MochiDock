using System.Text.Json.Nodes;
using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class SettingsLinkTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A pretend PC: its settings, what it knows, and the file it last wrote.</summary>
    private sealed class Pc(string name, string settings)
    {
        public Dictionary<string, JsonNode?> Settings = Read(settings);
        public LinkState State = new();
        public LinkFile File = new(name, [], new Dictionary<string, (string?, long)>());

        private static Dictionary<string, JsonNode?> Read(string json) => ((JsonObject)JsonNode.Parse(json)!).ToDictionary(p => p.Key, p => p.Value?.DeepClone());
        public Pc Set(string json) { foreach (var (k, v) in Read(json)) Settings[k] = v; return this; }
        public string Get(string key) => Settings[key]!.ToJsonString();
        public void Join(DateTimeOffset at, bool useOthers, params Pc[] others)
        {
            foreach (var group in LinkGroups.All) State.Join(group.Id, LinkGroups.Flatten(Settings), Sent(others), useOthers, at);
            Sync(at, others);
        }
        public void Sync(DateTimeOffset at, params Pc[] others)
        {
            State.Observe(LinkGroups.Flatten(Settings), at);
            var changes = State.Merge(Sent(others), (_, _) => true, at);
            foreach (var (k, v) in LinkGroups.Rebuild(Settings, changes)) Settings[k] = v;
            State.Applied(changes.Keys, LinkGroups.Flatten(Settings));
            File = State.ToFile(name);
        }
        // Through the text, as in the folder.
        private static List<LinkFile> Sent(Pc[] others) => others.Select(o => LinkFile.Parse(o.File.ToText())!).ToList();
    }

    private static (Pc A, Pc B) Linked()
    {
        var a = new Pc("a", """{"CapsuleTheme":"Matcha","ShowWeekTab":true,"Habits":[{"Id":"1","Name":"Water"}]}""");
        var b = new Pc("b", """{"CapsuleTheme":"Default","ShowWeekTab":false,"Habits":[]}""");
        a.Join(Start, true);
        b.Join(Start.AddMinutes(1), true, a);
        a.Sync(Start.AddMinutes(2), b);
        return (a, b);
    }

    [Fact]
    public void NoSettingIsInTwoPlacesAndNothingPrivateIsShared()
    {
        var shared = LinkGroups.All.SelectMany(g => g.Keys).ToList();
        var all = shared.Concat(LinkGroups.StayHere).Concat(SettingsTransfer.LocalOnlyKeys).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        foreach (var key in new[] { "WeatherCity", "PrayerSoundMode", "ImapAccounts", "RemoteGowaUrl", "RemoteWebhookToken", "PrivacyScreenPinHash" }) Assert.DoesNotContain(key, shared);
        Assert.Equal(["tasks", "fasting", "prayers", "daylog", "chats"], LinkGroups.All.Where(g => !g.Default).Select(g => g.Id));
    }

    [Fact]
    public void JoiningTakesTheLinkedSettings()
    {
        var (a, b) = Linked();
        Assert.Equal("\"Matcha\"", b.Get("CapsuleTheme"));
        Assert.Equal("true", b.Get("ShowWeekTab"));
        Assert.Contains("Water", b.Get("Habits"));
        Assert.Equal("\"Matcha\"", a.Get("CapsuleTheme"));
    }

    [Fact]
    public void JoiningCanSendThisPcsSettingsInstead()
    {
        var a = new Pc("a", """{"CapsuleTheme":"Matcha","Habits":[{"Id":"1","Name":"Water"}]}""");
        var b = new Pc("b", """{"CapsuleTheme":"Default","Habits":[{"Id":"2","Name":"Read"}]}""");
        a.Join(Start, true);
        b.Join(Start.AddMinutes(1), false, a);
        a.Sync(Start.AddMinutes(2), b);
        Assert.Equal("\"Default\"", a.Get("CapsuleTheme"));
        foreach (var pc in new[] { a, b }) { Assert.Contains("Water", pc.Get("Habits")); Assert.Contains("Read", pc.Get("Habits")); }
    }

    [Fact]
    public void WhenBothThinkTheyAreFirstTheFirstOneWins()
    {
        var a = new Pc("a", """{"CapsuleTheme":"Matcha","ShowWeekTab":true}""");
        var b = new Pc("b", """{"CapsuleTheme":"Default","ShowWeekTab":false}""");
        a.Join(Start, true);
        b.Join(Start.AddMinutes(5), true);   // a's file had not arrived
        b.Sync(Start.AddMinutes(6), a);
        a.Sync(Start.AddMinutes(6), b);
        foreach (var pc in new[] { a, b }) Assert.Equal(("\"Matcha\"", "true"), (pc.Get("CapsuleTheme"), pc.Get("ShowWeekTab")));
    }

    [Fact]
    public void ChangesOnBothPcsAreKeptAndTheNewestWins()
    {
        var (a, b) = Linked();
        // Offline: each changes something else, and both change the theme.
        a.Set("""{"CapsuleTheme":"Default","ShowWeekTab":false}""").Sync(Start.AddHours(1));
        b.Set("""{"CapsuleTheme":"KuroNight","Mascot":"Shiro"}""").Sync(Start.AddHours(2));
        a.Sync(Start.AddHours(3), b);
        b.Sync(Start.AddHours(3), a);
        foreach (var pc in new[] { a, b })
            Assert.Equal(("\"KuroNight\"", "false", "\"Shiro\""), (pc.Get("CapsuleTheme"), pc.Get("ShowWeekTab"), pc.Get("Mascot")));
        string before = a.File.ToText() + b.File.ToText();
        a.Sync(Start.AddHours(4), b); b.Sync(Start.AddHours(4), a);
        Assert.Equal(before, a.File.ToText() + b.File.ToText());   // nothing goes back and forth
    }

    [Fact]
    public void HabitsAreJoinedOneByOneAndADeletedOneStaysGone()
    {
        var (a, b) = Linked();
        a.Set("""{"Habits":[{"Id":"1","Name":"Water"},{"Id":"2","Name":"Read"}]}""").Sync(Start.AddHours(1));
        b.Set("""{"Habits":[{"Id":"3","Name":"Walk"}]}""").Sync(Start.AddHours(1));
        for (int i = 2; i < 4; i++) { a.Sync(Start.AddHours(i), b); b.Sync(Start.AddHours(i), a); }
        foreach (var pc in new[] { a, b })
        {
            Assert.DoesNotContain("Water", pc.Get("Habits"));
            Assert.Contains("Read", pc.Get("Habits"));
            Assert.Contains("Walk", pc.Get("Habits"));
        }
    }

    [Fact]
    public void AnOlderVersionThatKeepsOnlyPartOfAValueDoesNotUndoIt()
    {
        var (a, b) = Linked();
        a.Set("""{"HeaderTabOrder":["Media","Brandnew","Weather"]}""").Sync(Start.AddHours(1));
        b.State.Observe(LinkGroups.Flatten(b.Settings), Start.AddHours(1));
        var changes = b.State.Merge([a.File], (_, _) => true, Start.AddHours(1));
        b.Settings["HeaderTabOrder"] = JsonNode.Parse("""["Media","Weather"]""");   // it does not know the new tab
        b.State.Applied(changes.Keys, LinkGroups.Flatten(b.Settings));
        b.Sync(Start.AddHours(2), a);
        a.Sync(Start.AddHours(2), b);
        Assert.Contains("Brandnew", a.Get("HeaderTabOrder"));
        Assert.DoesNotContain("Brandnew", b.Get("HeaderTabOrder"));
    }

    [Fact]
    public void ASettingFromAnUpdateNeverBeatsAChoice()
    {
        var (a, b) = Linked();
        a.Set("""{"DockStyle":"Floating"}""").Sync(Start.AddHours(1), b);
        a.Set("""{"DockStyle":"Notch"}""").Sync(Start.AddHours(2), b);
        b.Set("""{"DockStyle":"Floating"}""").Sync(Start.AddHours(3), a);   // updated later, with the default
        a.Sync(Start.AddHours(4), b);
        Assert.Equal(("\"Notch\"", "\"Notch\""), (a.Get("DockStyle"), b.Get("DockStyle")));
    }

    [Fact]
    public void OnlyTickedGroupsAreWrittenOrTaken()
    {
        var a = new Pc("a", """{"CapsuleTheme":"Matcha","ShowWeekTab":true,"WhatsAppChatNames":{"123":"Someone"},"WeatherCity":"Tokyo"}""");
        a.State.Join("look", LinkGroups.Flatten(a.Settings), [], true, Start);
        a.Sync(Start);
        string text = a.File.ToText();
        Assert.Contains("Matcha", text);
        foreach (var other in new[] { "ShowWeekTab", "Someone", "Tokyo" }) Assert.DoesNotContain(other, text);

        var b = new Pc("b", """{"CapsuleTheme":"Default","ShowWeekTab":false}""");
        b.State.Join("tabs", LinkGroups.Flatten(b.Settings), [], true, Start);
        b.Sync(Start.AddHours(1), a);
        Assert.Equal("\"Default\"", b.Get("CapsuleTheme"));
        a.State.Leave("look");
        a.Sync(Start.AddHours(1));
        Assert.Empty(a.File.Values);
        Assert.Equal("\"Matcha\"", a.Get("CapsuleTheme"));
    }

    [Fact]
    public void AUselessOrImpossibleValueIsLeftAlone()
    {
        var (a, _) = Linked();
        var bad = new LinkFile("c", ["look", "tabs"], new Dictionary<string, (string?, long)>
        {
            ["CapsuleTheme"] = ("[1]", Start.AddDays(1).ToUnixTimeMilliseconds()), ["ShowWeekTab"] = ("false", long.MaxValue),
        });
        Assert.Empty(a.State.Merge([bad], (key, _) => key != "CapsuleTheme", Start.AddDays(2)));
        Assert.Equal("\"Matcha\"", a.State.Values["CapsuleTheme"].Value);
    }

    [Theory]
    [InlineData("")][InlineData("{")][InlineData("[]")][InlineData("null")][InlineData("{\"Format\":\"MochiDock-settings/2\",\"Pc\":\"a\",\"Groups\":[],\"Values\":{}}")]
    [InlineData("{\"Format\":3}")]
    public void AFileThatIsNotWholeOrTooNewIsNotRead(string text) => Assert.Null(LinkFile.Parse(text));

    [Fact]
    public void UnknownAndPrivateSettingsInAFileAreIgnored()
    {
        var file = LinkFile.Parse("""{"Format":"MochiDock-settings/1","Pc":"a","Groups":["look","later"],"Values":{"CapsuleTheme":{"Changed":5,"Value":"Matcha"},"Mascot":{"Changed":5,"Value":null},"ShowWeekTab":{"Changed":5,"Value":true},"WeatherCity":{"Changed":5,"Value":"X"},"RemoteWebhookToken":{"Changed":5,"Value":"X"},"FromTheFuture":{"Changed":5,"Value":1}}}""")!;
        Assert.Equal(["CapsuleTheme"], file.Values.Keys);
    }
}
