using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// The update check, What's New and one-click update live in UpdatesViewModel; this file hosts it (IUpdatesHost): the capsule
// notice, the install confirmation and the shutdown that hands over to the setup. Settings, UpdateSettings and
// IsFirstRunWelcomeVisible are implemented by the existing public members of MainViewModel.
public partial class MainViewModel : IUpdatesHost
{
    /// <summary>The updater: check, banner, chip, What's New and install. Created in the constructor; checks start with <see cref="UpdatesViewModel.Start"/>.</summary>
    public UpdatesViewModel Updates { get; }

    bool IUpdatesHost.CanShowUpdateNotice() => UpdateAnnouncePolicy.CanShowCapsule(
        _isExpanded,
        _hardwarePresentationSuppressed,
        _wasGaming,
        _isWorkstationLocked,
        _displayAwake,
        IsNotificationInMainPill,
        IsPrayerArrivalVisible || IsPrayerReminderVisible,
        IsHardwareNoticeVisible,
        ShouldShowNotification("Updates"));

    void IUpdatesHost.ShowUpdateNotice(string text)
    {
        ShowCapsuleNotice(CapsuleNoticeKind.Update, text, 12);
        SoundService.PlayNotificationSound();
        NotifyHardwareNotice();
    }

    bool IUpdatesHost.ConfirmUpdate(UpdatePrompt prompt) => MochiDock.Views.MochiDialog.Confirm(
        new MochiDock.Views.DialogSpec($"Update to MochiDock {prompt.Version}?",
            "MochiDock closes for about 20 seconds while the update installs, then starts again.",
            ConfirmText: "Update now", CancelText: "Not now", ListTitle: "What's new",
            Note: "Your settings are kept.", Releases: prompt.Releases),
        System.Windows.Application.Current?.MainWindow);

    void IUpdatesHost.ShutdownForUpdate() => System.Windows.Application.Current?.Shutdown();

    private void OnDockCollapsedForUpdateNotice()
    {
        if (!_isExpanded) Updates.RetryPendingNotice();
    }
}
