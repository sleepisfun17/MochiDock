using MochiDock.Core;

namespace MochiDock.Tests;

public class MessageTaskTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 9, 0, 0);   // a Wednesday

    [Fact]
    public void TheTitleIsTheSubjectOrTheFirstLine()
    {
        Assert.Equal("Invoice December", MessageTask.Create("Ana", "Outlook", "Re: FW: Invoice  December", "Hi,\nplease pay")!.Title);
        Assert.Equal("Can you call me?", MessageTask.Create("Ana", "WhatsApp", null, "\n  Can you\tcall me?\r\nIt is urgent")!.Title);
        Assert.Null(MessageTask.Create("Ana", "WhatsApp", " ", "\n "));
    }

    [Fact]
    public void ALongTitleIsCutAtAWordAndStaysInTheBox()
    {
        string title = MessageTask.Create(null, null, null, string.Join(' ', Enumerable.Repeat("report", 60)))!.Title;
        Assert.EndsWith("report…", title);
        Assert.InRange(title.Length, 100, MessageTask.MaxTitleLength);
        // An emoji is not cut in half.
        Assert.False(char.IsHighSurrogate(MessageTask.Create(null, null, null, "a" + string.Concat(Enumerable.Repeat("😀", 100)))!.Title[^2]));
    }

    [Fact]
    public void ADateInTheMessageIsOnlyOfferedUntilTheTextIsEdited()
    {
        var message = MessageTask.Create("Ana", "WhatsApp", null, "Dinner tomorrow 19:00")!;
        var before = message.Options(message.Title, Now);
        Assert.Equal(["", "Tomorrow 19:00"], before.Select(o => o.When));
        Assert.Equal(["Dinner tomorrow 19:00", "Dinner"], before.Select(o => o.Text));
        Assert.Equal(["Tomorrow 19:00", ""], message.Options("Book dinner tomorrow 19:00", Now).Select(o => o.When));
        Assert.Single(message.Options("Book dinner", Now));
        Assert.Empty(message.Options("  ", Now));
    }

    [Fact]
    public void TheNoteNamesTheSenderAndKeepsWhatTheTitleDoesNotSay()
    {
        var message = MessageTask.Create("Ana", "WhatsApp", null, "Send the photos")!;
        Assert.Equal("From Ana · WhatsApp", message.NoteFor("Send the photos tomorrow"));
        Assert.Equal("From Ana · WhatsApp\nSend the photos", message.NoteFor("Photos"));
        Assert.Null(MessageTask.Create(null, null, null, "Copied")!.NoteFor("Copied"));
        Assert.Equal("One\nTwo", MessageTask.Create(null, null, null, "One\nTwo")!.NoteFor("One"));
    }
}
