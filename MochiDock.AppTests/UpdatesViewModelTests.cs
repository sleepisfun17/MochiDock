using System.ComponentModel;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>
/// The updater view model against a fake host and a fake release check: no network, no dialog, no shutdown. Covers the check,
/// the capsule notice (shown once, deferred while the capsule is busy), the nudge, the install confirmation and What's New.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class UpdatesViewModelTests(WpfFixture wpf)
{
    private const string Newer = "99.0.0";

    private sealed class FakeHost : IUpdatesHost
    {
        public AppSettings Settings { get; } = new();
        public bool IsFirstRunWelcomeVisible { get; set; }
        public bool CapsuleFree { get; set; } = true;
        public List<string> Notices { get; } = new();
        public List<UpdatePrompt> Prompts { get; } = new();
        public bool Answer { get; set; }
        public bool ShutDown { get; private set; }

        public void UpdateSettings(Action<AppSettings> change, SettingsApply effects = SettingsApply.None) => change(Settings);
        public bool CanShowUpdateNotice() => CapsuleFree;
        public void ShowUpdateNotice(string text) => Notices.Add(text);
        public bool ConfirmUpdate(UpdatePrompt prompt) { Prompts.Add(prompt); return Answer; }
        public void ShutdownForUpdate() => ShutDown = true;
    }

    private static UpdateOffer Offer(bool withInstaller = true) => new(
        Newer,
        UpdateFeed.ReleasePrefix + "releases/tag/v" + Newer,
        withInstaller ? new UpdateInstallerAsset("MochiDock-Setup.exe", UpdateFeed.ReleasePrefix + "releases/download/x/setup.exe", new string('a', 64), 1024) : null,
        Releases: [new ReleaseNotes(Newer, null, [new ReleaseChange("Added", "One", "first")]), new ReleaseNotes("98.0.0", null, [new ReleaseChange("Fixed", "", "Second.")])]);

    private static Func<string, CancellationToken, Task<UpdateCheckResult>> Returns(UpdateCheckResult result, Action? onCall = null) =>
        (_, _) => { onCall?.Invoke(); return Task.FromResult(result); };

    private static UpdateCheckResult Available(bool withInstaller = true) => new(UpdateCheckState.Available, Offer(withInstaller), "");

    [Fact]
    public void AnAutomaticCheckIsSkippedWhenTurnedOff() => wpf.Run(() =>
    {
        var host = new FakeHost();
        host.Settings.CheckForUpdates = false;
        int calls = 0;
        var vm = new UpdatesViewModel(host, Returns(Available(), () => calls++), () => true);

        vm.CheckAsync(manual: false).GetAwaiter().GetResult();
        Assert.Equal(0, calls);

        vm.CheckAsync(manual: true).GetAwaiter().GetResult();
        Assert.Equal(1, calls);
        Assert.True(vm.HasUpdate);
    });

    [Fact]
    public void AnAutomaticCheckAnnouncesTheUpdateOnce() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new UpdatesViewModel(host, Returns(Available()), () => true);

        vm.CheckAsync(manual: false).GetAwaiter().GetResult();

        Assert.True(vm.HasUpdate);
        Assert.True(vm.IsNudgeVisible);
        Assert.True(vm.CanInstall);
        Assert.Equal(UpdateChipState.Install, vm.ChipState);
        Assert.NotNull(host.Settings.LastUpdateCheckUtc);
        Assert.Equal(Newer, host.Settings.LastAnnouncedUpdate);
        Assert.Single(host.Notices);
        Assert.Contains("Tap to update", host.Notices[0]);

        vm.CheckAsync(manual: false).GetAwaiter().GetResult();   // the same version is not announced again
        Assert.Single(host.Notices);
    });

    [Fact]
    public void AManualCheckNeverPopsTheCapsuleNotice() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new UpdatesViewModel(host, Returns(Available()), () => true);

        vm.CheckAsync(manual: true).GetAwaiter().GetResult();

        Assert.True(vm.HasUpdate);
        Assert.Empty(host.Notices);
    });

    [Fact]
    public void TheNoticeWaitsWhileTheCapsuleIsBusy() => wpf.Run(() =>
    {
        var host = new FakeHost { CapsuleFree = false };
        var vm = new UpdatesViewModel(host, Returns(Available()), () => true);

        vm.CheckAsync(manual: false).GetAwaiter().GetResult();
        Assert.Empty(host.Notices);
        Assert.True(vm.HasPendingNotice);
        Assert.Equal("", host.Settings.LastAnnouncedUpdate);   // announced only once actually shown

        host.CapsuleFree = true;
        vm.RetryPendingNotice();

        Assert.Single(host.Notices);
        Assert.False(vm.HasPendingNotice);
        Assert.Equal(Newer, host.Settings.LastAnnouncedUpdate);
        vm.Stop();
    });

    [Fact]
    public void ACopyThatCannotSelfUpdateOffersTheReleasePage() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new UpdatesViewModel(host, Returns(Available()), () => false);

        vm.CheckAsync(manual: true).GetAwaiter().GetResult();

        Assert.False(vm.CanInstall);
        Assert.Equal(UpdateChipState.Available, vm.ChipState);
        Assert.True(vm.HasInstallHint);
        Assert.Equal("Download", vm.BannerActionText);
    });

    [Fact]
    public void DismissingTheNudgeKeepsTheUpdateListed() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new UpdatesViewModel(host, Returns(Available()), () => true);
        vm.CheckAsync(manual: true).GetAwaiter().GetResult();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.DismissNudge();

        Assert.Equal(Newer, host.Settings.DismissedUpdateVersion);
        Assert.False(vm.IsNudgeVisible);
        Assert.False(vm.IsBannerShown);
        Assert.True(vm.HasUpdate);
        Assert.Contains(nameof(UpdatesViewModel.IsNudgeVisible), changed);
    });

    [Fact]
    public void AFailedCheckKeepsTheKnownUpdateAndDoesNotRecordACheck() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var result = Available();
        var vm = new UpdatesViewModel(host, (_, _) => Task.FromResult(result), () => true);
        vm.CheckAsync(manual: true).GetAwaiter().GetResult();
        var firstCheck = host.Settings.LastUpdateCheckUtc;

        result = new UpdateCheckResult(UpdateCheckState.Failed, null, "GitHub could not be reached.");
        vm.CheckAsync(manual: true).GetAwaiter().GetResult();

        Assert.True(vm.HasUpdate);
        Assert.Equal(firstCheck, host.Settings.LastUpdateCheckUtc);
    });

    [Fact]
    public void ADeclinedInstallDownloadsNothing() => wpf.Run(() =>
    {
        var host = new FakeHost { Answer = false };
        var vm = new UpdatesViewModel(host, Returns(Available()), () => true);
        vm.CheckAsync(manual: true).GetAwaiter().GetResult();

        vm.InstallAsync().GetAwaiter().GetResult();

        Assert.Single(host.Prompts);
        Assert.Equal(Newer, host.Prompts[0].Version);
        Assert.Equal([Newer, "98.0.0"], host.Prompts[0].Releases.Select(r => r.Version));   // the skipped version is included
        Assert.False(vm.IsConfirming);
        Assert.False(vm.IsDownloading);
        Assert.False(host.ShutDown);
        Assert.True(vm.CanInstall);
    });

    [Fact]
    public void InstallIsNotOfferedWithoutAVerifiableSetup() => wpf.Run(() =>
    {
        var host = new FakeHost { Answer = true };
        var vm = new UpdatesViewModel(host, Returns(Available(withInstaller: false)), () => true);
        vm.CheckAsync(manual: true).GetAwaiter().GetResult();

        vm.InstallAsync().GetAwaiter().GetResult();

        Assert.False(vm.CanInstall);
        Assert.Empty(host.Prompts);
    });

    [Fact]
    public void WhatsNewWaitsBehindTheWelcomeBanner() => wpf.Run(() =>
    {
        var host = new FakeHost { IsFirstRunWelcomeVisible = true };
        var vm = new UpdatesViewModel(host, Returns(new UpdateCheckResult(UpdateCheckState.UpToDate, null, "")), () => true);
        host.Settings.OnboardingDismissed = true;
        vm.InitializeWhatsNew();
        if (vm.WhatsNewHighlights.Count == 0) return;   // a build without notes for its version shows no banner at all

        Assert.False(vm.IsWhatsNewBannerVisible);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        host.IsFirstRunWelcomeVisible = false;
        vm.OnWelcomeVisibilityChanged();

        Assert.Contains(nameof(UpdatesViewModel.IsWhatsNewBannerVisible), changed);
        Assert.True(vm.IsWhatsNewBannerVisible);

        vm.DismissWhatsNew();
        Assert.False(vm.IsWhatsNewBannerVisible);
        Assert.Equal(vm.CurrentVersionText, host.Settings.LastSeenVersion);
    });

    [Fact]
    public void TurningAutomaticChecksOffSaves() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new UpdatesViewModel(host, Returns(Available()), () => true);
        string? raised = null;
        vm.PropertyChanged += (_, e) => raised = e.PropertyName;

        vm.CheckForUpdates = false;

        Assert.False(host.Settings.CheckForUpdates);
        Assert.Equal(nameof(UpdatesViewModel.CheckForUpdates), raised);
    });
}
