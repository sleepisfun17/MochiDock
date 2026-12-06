using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>
/// The WhatsApp card against a fake dock and a fake GOWA connection. The main promise: a reply draft belongs to the chat it was
/// typed for. New messages, read receipts, muting, dismissing and failed sends may move the card to another chat, but the text in
/// the reply box never goes with it, so it can never be sent to someone else.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class WhatsAppViewModelTests(WpfFixture wpf)
{
    private sealed class FakeHost : IWhatsAppHost
    {
        public AppSettings Settings { get; } = new();
        public bool Shown { get; set; } = true;
        public int Cleared { get; private set; }
        public List<bool> SilentChanges { get; } = new();
        public void UpdateSettings(Action<AppSettings> change, SettingsApply effects = SettingsApply.None) => change(Settings);
        public bool ShouldShowWhatsApp() => Shown;
        public void RunSilently(bool silent, Action change) { SilentChanges.Add(silent); change(); }
        public void WhatsAppCurrentChanged(bool hasCurrent) { }
        public void WhatsAppCleared() => Cleared++;
    }

    private sealed class FakeClient : IWhatsAppClient
    {
        public List<(string Jid, string Text, string Device)> Sent { get; } = new();
        public List<string> Muted { get; } = new();
        public bool SendSucceeds { get; set; } = true;
        public TaskCompletionSource<bool>? PendingSend { get; set; }
        public IReadOnlyList<GowaAccount> Accounts { get; } = Array.Empty<GowaAccount>();
        public string MuteKeyFor(string chatJid, string? deviceId) => chatJid;
        public void AddMutedChat(string entry) => Muted.Add(entry);
        public void AddAllowedGroup(string entry) { }
        public Task<List<WhatsAppNotification>> FetchRecentChatHistoryAsync(string chatJid, int limit = 10, string deviceId = "") => Task.FromResult(new List<WhatsAppNotification>());
        public Task<bool> SendReplyAsync(string toJid, string message, string deviceId = "")
        {
            if (PendingSend != null) return PendingSend.Task;
            if (SendSucceeds) Sent.Add((toJid, message, deviceId));
            return Task.FromResult(SendSucceeds);
        }
        public Task MarkChatReadAsync(string chatJid, IEnumerable<string> remoteIds, string deviceId = "") => Task.CompletedTask;
        public void OpenDashboard() { }
    }

    private const string Ana = "111@s.whatsapp.net", Ben = "222@s.whatsapp.net";

    private static WhatsAppNotification Message(string jid, string text, string name) =>
        new() { FromJid = jid, Sender = name, SenderName = name, Message = text, DeviceId = "phone", RemoteId = Guid.NewGuid().ToString("N") };

    private static (WhatsAppViewModel Vm, FakeHost Host, FakeClient Client) Create()
    {
        var host = new FakeHost();
        var client = new FakeClient();
        return (new WhatsAppViewModel(host, client), host, client);
    }

    // The fake connection completes at once, so the send finishes before this returns.
    private static void Send(WhatsAppViewModel vm) => vm.SendReplyAsync().GetAwaiter().GetResult();

    [Fact]
    public void ADraftStaysWithItsChatWhenAnotherMessageArrives() => wpf.Run(() =>
    {
        var (vm, _, client) = Create();
        vm.Receive(Message(Ana, "hi", "Ana"), shown: true);
        vm.ReplyText = "for Ana";

        var fromBen = Message(Ben, "hello", "Ben");
        vm.Receive(fromBen, shown: true);
        Assert.Equal(Ana, vm.Current!.FromJid);       // writing to Ana: the card stays on Ana
        Assert.Equal("for Ana", vm.ReplyText);

        vm.SelectMessage(fromBen);
        Assert.Equal("", vm.ReplyText);               // Ben's box starts empty
        Send(vm);
        Assert.Empty(client.Sent);

        vm.SelectMessage(vm.Messages.First(m => m.FromJid == Ana));
        Assert.Equal("for Ana", vm.ReplyText);
        Send(vm);
        Assert.Equal((Ana, "for Ana", "phone"), Assert.Single(client.Sent));
    });

    [Fact]
    public void MutingAChatDropsItsDraftInsteadOfSendingItToTheNextChat() => wpf.Run(() =>
    {
        var (vm, host, client) = Create();
        vm.Receive(Message(Ben, "hello", "Ben"), shown: true);
        vm.SelectMessage(vm.Messages[0]);
        var fromAna = Message(Ana, "hi", "Ana");
        vm.Receive(fromAna, shown: true);
        vm.SelectMessage(fromAna);
        vm.ReplyText = "only for Ana";

        vm.MuteCurrentChat();

        Assert.Equal(Ben, vm.Current!.FromJid);
        Assert.Equal("", vm.ReplyText);
        Send(vm);
        Assert.Empty(client.Sent);
        Assert.Contains(Ana, client.Muted);
        Assert.Contains(Ana, host.Settings.MutedWhatsAppChatJids);
    });

    [Fact]
    public void ReadReceiptsKeepTheShownChatAndMoveOnWithoutItsDraft() => wpf.Run(() =>
    {
        var (vm, _, client) = Create();
        vm.Receive(Message(Ben, "hello", "Ben"), shown: true);
        vm.SelectMessage(vm.Messages[0]);
        vm.ReplyText = "for Ben";
        vm.Receive(Message(Ana, "hi", "Ana"), shown: true);
        vm.SelectMessage(vm.Messages.First(m => m.FromJid == Ana));
        vm.ReplyText = "for Ana";

        // Ben was read on the phone: Ana stays shown with her draft.
        Assert.False(vm.ApplyRead(Ben, null, "phone"));
        Assert.Equal(Ana, vm.Current!.FromJid);
        Assert.Equal("for Ana", vm.ReplyText);

        // A new Ben message, then Ana was read on the phone: the card moves to Ben, with Ben's box, not Ana's text.
        vm.Receive(Message(Ben, "again", "Ben"), shown: true);
        Assert.False(vm.ApplyRead(Ana, null, "phone"));
        Assert.Equal(Ben, vm.Current!.FromJid);
        Assert.Equal("for Ben", vm.ReplyText);
        Send(vm);
        Assert.Equal((Ben, "for Ben", "phone"), Assert.Single(client.Sent));
    });

    [Fact]
    public void DismissingTheShownMessageLoadsTheNextChatsOwnDraft() => wpf.Run(() =>
    {
        var (vm, _, _) = Create();
        vm.Receive(Message(Ben, "hello", "Ben"), shown: true);
        vm.SelectMessage(vm.Messages[0]);
        vm.ReplyText = "for Ben";
        var fromAna = Message(Ana, "hi", "Ana");
        vm.Receive(fromAna, shown: true);
        vm.SelectMessage(fromAna);
        vm.ReplyText = "for Ana";

        vm.DismissMessage(fromAna);

        Assert.Equal(Ben, vm.Current!.FromJid);
        Assert.Equal("for Ben", vm.ReplyText);
    });

    [Fact]
    public void AFailedSendPutsTheTextBackAsThatChatsDraft() => wpf.Run(() =>
    {
        var (vm, _, client) = Create();
        vm.Receive(Message(Ana, "hi", "Ana"), shown: true);
        vm.ReplyText = "  see you  ";
        client.SendSucceeds = false;

        Send(vm);

        Assert.Equal("see you", vm.ReplyText);
        Assert.False(vm.IsReplyGraceActive);
        Assert.Empty(client.Sent);
    });

    [Fact]
    public void ReadingEverythingClearsTheCard() => wpf.Run(() =>
    {
        var (vm, host, _) = Create();
        vm.Receive(Message(Ana, "hi", "Ana"), shown: true);
        vm.ReplyText = "draft";

        Assert.True(vm.ApplyRead(Ana, null, "phone"));

        Assert.Null(vm.Current);
        Assert.Empty(vm.Messages);
        Assert.Empty(vm.Conversations);
        Assert.Equal("", vm.ReplyText);
        Assert.Equal(1, host.Cleared);
    });

    [Fact]
    public void AMessageWhileWhatsAppIsQuietIsShownSilently() => wpf.Run(() =>
    {
        var (vm, host, _) = Create();
        vm.Receive(Message(Ana, "hi", "Ana"), shown: false);

        Assert.Equal(Ana, vm.Current!.FromJid);
        Assert.Equal(new[] { true }, host.SilentChanges);
        Assert.Equal("Reply to Ana…", vm.ReplyHint);
    });

    [Fact]
    public void AFailedSendSetsAnInlineErrorAndClearsOnNextEdit() => wpf.Run(() =>
    {
        var (vm, _, client) = Create();
        vm.Receive(Message(Ana, "hi", "Ana"), shown: true);
        vm.ReplyText = "hello";
        client.SendSucceeds = false;

        Send(vm);

        Assert.True(vm.HasSendError);
        Assert.NotEmpty(vm.SendErrorText);
        vm.ReplyText = "hello again";
        Assert.False(vm.HasSendError);
    });

    [Fact]
    public void AFailedQuickReactionPreservesChatAndDraft() => wpf.Run(() =>
    {
        var (vm, host, client) = Create();
        vm.Receive(Message(Ana, "hi", "Ana"), shown: true);
        vm.ReplyText = "unsent draft";
        client.SendSucceeds = false;

        vm.SendQuickReactionAsync("👍").GetAwaiter().GetResult();

        Assert.NotNull(vm.Current);
        Assert.Single(vm.Messages);
        Assert.Equal("unsent draft", vm.ReplyText);
        Assert.Equal(0, host.Cleared);
        Assert.True(vm.HasSendError);
        Assert.Empty(client.Sent);
    });

    [Fact]
    public void ConcurrentSendIsBlockedWhileSending() => wpf.Run(() =>
    {
        var (vm, _, client) = Create();
        vm.Receive(Message(Ana, "hi", "Ana"), shown: true);
        var tcs = new TaskCompletionSource<bool>();
        client.PendingSend = tcs;

        vm.ReplyText = "first";
        var first = vm.SendReplyAsync();
        Assert.True(vm.IsSendingReply);
        Assert.False(vm.CanSendReply);

        var second = vm.SendQuickReactionAsync("👍");
        Assert.True(second.IsCompleted);

        client.PendingSend = null;
        tcs.SetResult(true);
        first.GetAwaiter().GetResult();
        Assert.False(vm.IsSendingReply);
        Assert.True(vm.CanSendReply);
    });
}
