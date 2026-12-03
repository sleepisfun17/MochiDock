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

    // The capsule notice currently shown is the "update available" one (a click opens Settings and offers the install).
    private bool _noticeIsUpdate;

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
        _noticeIsAi = false; _noticeIsAgenda = false; _noticeIsGame = false; _noticeIsDevice = false; _noticeIsWeather = false; _noticeIsWelcome = false; _noticeHeatModule = null;
        _noticeIsUpdate = true;
        _hardwareNoticeText = text;
        _hardwareNoticeUntil = DateTimeOffset.UtcNow.AddSeconds(12);
        StartHardwareNoticeTimer(12);
        SoundService.PlayNotificationSound();
        NotifyHardwareNotice();
    }

    bool IUpdatesHost.ConfirmUpdate(string prompt)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        var answer = owner is { IsVisible: true }
            ? System.Windows.MessageBox.Show(owner, prompt, "Update MochiDock", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question)
            : System.Windows.MessageBox.Show(prompt, "Update MochiDock", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
        return answer == System.Windows.MessageBoxResult.Yes;
    }

    void IUpdatesHost.ShutdownForUpdate() => System.Windows.Application.Current?.Shutdown();

    private void OnDockCollapsedForUpdateNotice()
    {
        if (!_isExpanded) Updates.RetryPendingNotice();
    }
}
