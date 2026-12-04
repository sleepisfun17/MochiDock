using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class NotificationCardViewModelTests(WpfFixture wpf)
{
    private sealed class FakeHost : INotificationCardHost
    {
        public List<(IslandCardType Kind, bool HasCurrent, bool Shown)> Changes { get; } = [];
        public List<IslandCardType> Cleared { get; } = [];
        public int CollapseCount { get; private set; }

        public void NotificationCardCurrentChanged(IslandCardType kind, bool hasCurrent, bool shown) => Changes.Add((kind, hasCurrent, shown));
        public void NotificationCardCleared(IslandCardType kind) => Cleared.Add(kind);
        public void CollapseNotificationDock() => CollapseCount++;
    }

    private sealed class FakeMail : IMailService
    {
        public string ServiceName => "Fake mail";
        public bool IsAvailable => true;
        public event Action<EmailNotification>? EmailReceived { add { } remove { } }
        public HashSet<EmailNotification> CanRead { get; } = [];
        public List<EmailNotification> Opened { get; } = [];
        public List<EmailNotification> Marked { get; } = [];

        public void Start() { }
        public void Stop() { }
        public void OpenEmail(EmailNotification email) => Opened.Add(email);
        public void MarkAsRead(EmailNotification email) => Marked.Add(email);
        public bool CanMarkAsRead(EmailNotification email) => CanRead.Contains(email);
    }

    [Fact]
    public void EmailKeepsTheLastTenAndReportsSilentArrivalsWithoutAnnouncingThem() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new EmailViewModel(host, new FakeMail());
        var emails = Enumerable.Range(1, 11).Select(i => new EmailNotification { Subject = $"Mail {i}" }).ToArray();
        foreach (var email in emails) vm.Receive(email, shown: false);

        Assert.Equal(emails.Reverse().Take(10), vm.Messages);
        Assert.Same(emails[^1], vm.Current);
        Assert.Equal(emails.Length, host.Changes.Count);
        Assert.All(host.Changes, change => Assert.Equal((IslandCardType.Email, true, false), change));
    });

    [Fact]
    public void MarkReadFollowsTheSelectedSourceAndDismissesOnlyThatEmail() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var mail = new FakeMail();
        var vm = new EmailViewModel(host, mail);
        var webmail = new EmailNotification { ClientSource = "Webmail" };
        var mailspring = new EmailNotification { ClientSource = "Mailspring" };
        mail.CanRead.Add(webmail);
        vm.Receive(webmail, shown: true);
        vm.Receive(mailspring, shown: true);
        Assert.False(vm.CanMarkCurrentRead);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        vm.SelectMessage(webmail);
        Assert.True(vm.CanMarkCurrentRead);
        Assert.Equal("Mark this email as read on the mail server", vm.MarkReadTooltip);
        Assert.Contains(nameof(EmailViewModel.CanMarkCurrentRead), changed);
        Assert.Contains(nameof(EmailViewModel.MarkReadTooltip), changed);
        vm.MarkCurrentRead();

        Assert.Same(webmail, Assert.Single(mail.Marked));
        Assert.Same(mailspring, Assert.Single(vm.Messages));
        Assert.Same(mailspring, vm.Current);
        Assert.Empty(host.Cleared);
    });

    [Fact]
    public void EmailSummaryOpensNewestWhileTheCardOpensItsSelectionAndClearsTheCard() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var mail = new FakeMail();
        var vm = new EmailViewModel(host, mail);
        var older = new EmailNotification { ClientSource = "Outlook" };
        var newer = new EmailNotification { ClientSource = "Mailspring" };
        Assert.False(vm.OpenNewest());
        vm.Receive(older, shown: true);
        vm.Receive(newer, shown: true);
        vm.SelectMessage(older);

        Assert.True(vm.OpenNewest());
        Assert.Same(newer, Assert.Single(mail.Opened));
        Assert.Same(older, vm.Current);
        Assert.Equal(2, vm.Messages.Count);
        Assert.Empty(host.Cleared);
        Assert.Equal(0, host.CollapseCount);

        vm.Open();
        Assert.Same(older, mail.Opened[1]);
        Assert.Empty(vm.Messages);
        Assert.Null(vm.Current);
        Assert.Equal((IslandCardType.Email, false, true), host.Changes[^1]);
        Assert.Equal(IslandCardType.Email, Assert.Single(host.Cleared));
        Assert.Equal(1, host.CollapseCount);
    });

    [Fact]
    public void DiscordCapsTheHistoryAndKeepsMutedMessagesOutOfTheAnnouncementQueue() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new DiscordViewModel(host, () => throw new InvalidOperationException("Discord must not launch from a toast"));
        for (uint id = 1; id <= 11; id++) vm.Receive(new DiscordNotification { ToastId = id }, shown: false);

        Assert.Equal(Enumerable.Range(2, 10).Reverse().Select(i => (uint)i), vm.Messages.Select(message => message.ToastId));
        Assert.Same(vm.Messages[0], vm.Current);
        Assert.Equal(11, host.Changes.Count);
        Assert.All(host.Changes, change => Assert.Equal((IslandCardType.Discord, true, false), change));
    });

    [Fact]
    public void DiscordRemovesExactToastIdsAndClearsTheCardWhenTheLastOneLeaves() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new DiscordViewModel(host, () => throw new InvalidOperationException("Discord must not launch when a toast leaves"));
        var older = new DiscordNotification { ToastId = 12, Sender = "Same sender" };
        var newer = new DiscordNotification { ToastId = 21, Sender = "Same sender" };
        vm.Receive(older, shown: true);
        vm.Receive(newer, shown: true);
        vm.SelectMessage(older);

        int changesBeforeUnknown = host.Changes.Count;
        vm.RemoveToast(99);
        Assert.Equal(changesBeforeUnknown, host.Changes.Count);
        Assert.Same(older, vm.Current);

        vm.RemoveToast(12);
        Assert.Same(newer, Assert.Single(vm.Messages));
        Assert.Same(newer, vm.Current);
        Assert.Empty(host.Cleared);

        vm.RemoveToast(21);
        Assert.Empty(vm.Messages);
        Assert.Null(vm.Current);
        Assert.Equal((IslandCardType.Discord, false, true), host.Changes[^1]);
        Assert.Equal(IslandCardType.Discord, Assert.Single(host.Cleared));
        Assert.Equal(0, host.CollapseCount);
    });

    [Fact]
    public void DiscordOpenClearsTheCardAndCollapsesTheDock() => wpf.Run(() =>
    {
        var host = new FakeHost();
        int opened = 0;
        var vm = new DiscordViewModel(host, () => opened++);
        vm.Receive(new DiscordNotification { ToastId = 7 }, shown: true);

        vm.Open();

        Assert.Equal(1, opened);
        Assert.Empty(vm.Messages);
        Assert.Null(vm.Current);
        Assert.Equal(IslandCardType.Discord, Assert.Single(host.Cleared));
        Assert.Equal(1, host.CollapseCount);
    });
}
