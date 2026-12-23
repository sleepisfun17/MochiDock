using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// Network status alerts: a capsule notice when the internet connection is lost, comes back, or keeps timing out.
/// <see cref="ConnectionMonitorService"/> probes and <see cref="ConnectionHealthTracker"/> decides; this only presents it, in the timed
/// notice slot (a short text line in the gaming capsule during a game). Tapping the notice opens the Network page.
/// </summary>
public partial class MainViewModel
{
    private ConnectionMonitorService? _connection;
    private bool _connectionLostAnnounced;

    public bool NetworkStatusAlerts
    {
        get => _settings?.NetworkStatusAlerts ?? true;
        set
        {
            if (_settings == null || _settings.NetworkStatusAlerts == value) return;
            UpdateSettings(s => s.NetworkStatusAlerts = value, SettingsApply.None);
            OnPropertyChanged();
        }
    }

    /// <summary>Starts or stops the probing to match the setting; there is no network traffic while it is off. Safe to call again.</summary>
    private void ApplyConnectionMonitor()
    {
        bool wanted = _settings.NetworkStatusAlerts && !_isWorkstationLocked && _displayAwake;
        if (!wanted)
        {
            _connection?.Stop();
            _connectionLostAnnounced = false;
            _hardwareService.ConnectionHealth = ConnectionState.Unknown;
            return;
        }
        if (_connection == null)
        {
            _connection = new ConnectionMonitorService(() => _hardwareService.PingHosts);
            _connection.Changed += change => App.BeginOnUI(() => OnConnectionChanged(change));
        }
        if (!_connection.IsRunning) _connection.Start();
    }

    private void OnConnectionChanged(ConnectionChange change)
    {
        if (_connection is not { } monitor || !monitor.IsRunning || !_settings.NetworkStatusAlerts) return;
        _hardwareService.ConnectionHealth = monitor.State;
        string text = ConnectionNotices.Text(change);
        // The return is only worth a line when the loss was shown.
        if (text.Length == 0 || (change.Kind == ConnectionChangeKind.Restored && !_connectionLostAnnounced)) return;

        if (_wasGaming)
        {
            AppLog.Info("Connection", $"Shown in the gaming capsule: \"{text}\".");
            if (change.Kind == ConnectionChangeKind.Lost) _connectionLostAnnounced = true;
            else if (change.Kind == ConnectionChangeKind.Restored) _connectionLostAnnounced = false;
            ShowGamingPassThrough(text);
            return;
        }
        if (_hardwarePresentationSuppressed || _isWorkstationLocked || !_displayAwake || IsNotificationInMainPill || IsPrayerArrivalVisible ||
            IsPrayerReminderVisible || !ShouldShowNotification("Hardware"))
        {
            AppLog.Info("Connection", $"Not shown (another notice, snooze or quiet hours): \"{text}\".");
            if (change.Kind == ConnectionChangeKind.Restored) _connectionLostAnnounced = false;
            return;
        }

        AppLog.Info("Connection", $"Shown: \"{text}\".");
        if (change.Kind == ConnectionChangeKind.Lost) _connectionLostAnnounced = true;
        else if (change.Kind == ConnectionChangeKind.Restored) _connectionLostAnnounced = false;
        var (title, detail) = CapsuleNoticePolicy.Lines(text);
        if (change.Kind == ConnectionChangeKind.Lost) detail = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Since {DateTime.Now:HH:mm}");
        ShowTwoLineNotice(CapsuleNoticeKind.Network, title, detail, change.Kind == ConnectionChangeKind.Lost ? 10 : 8, change.Kind switch
        {
            ConnectionChangeKind.Lost => NoticeTone.Problem,
            ConnectionChangeKind.Restored => NoticeTone.Good,
            _ => NoticeTone.Attention,
        });
        NotifyHardwareNotice();
        if (change.Kind != ConnectionChangeKind.Restored) SoundService.PlayNotificationSound();   // does nothing while notification sounds are off
    }

    /// <summary>Called when the PC wakes or unlocks: what was seen before the pause says nothing about now.</summary>
    private void RestartConnectionWatch()
    {
        _connection?.Reset();
        _connectionLostAnnounced = false;
    }
}
