using System.IO;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>A notice when a drive is almost full, at most once a day for each drive. A click opens the drives in Stats.</summary>
public partial class MainViewModel
{
    private static readonly TimeSpan DiskCheckEvery = TimeSpan.FromMinutes(30), DiskRetry = TimeSpan.FromMinutes(3);
    private DateTime _nextDiskCheckUtc = DateTime.UtcNow.AddMinutes(2);
    private bool _diskCheckRunning;

    public bool LowDiskNotice
    {
        get => _settings?.LowDiskNotice ?? true;
        set
        {
            if (_settings == null || _settings.LowDiskNotice == value) return;
            UpdateSettings(s => s.LowDiskNotice = value, SettingsApply.None);
            _nextDiskCheckUtc = DateTime.UtcNow;
            OnPropertyChanged();
        }
    }

    public int LowDiskLimitGb => LowDisk.ValidLimit(_settings?.LowDiskLimitGb ?? 0);

    public void SetLowDiskLimit(int gb)
    {
        if (gb == LowDiskLimitGb) return;
        UpdateSettings(s => { s.LowDiskLimitGb = gb; s.LowDiskToldOn = new(); }, SettingsApply.None);
        _nextDiskCheckUtc = DateTime.UtcNow;
    }

    // Once a minute from the clock; reads the drives every half hour, off the UI thread.
    private void CheckLowDisk()
    {
        if (!LowDiskNotice || _diskCheckRunning || DateTime.UtcNow < _nextDiskCheckUtc) return;
        if (IsHardwareNoticeVisible || !CanShowWeatherNotice()) return;   // tried again next minute
        _diskCheckRunning = true;
        UiAsync.Fire(async () =>
        {
            try { ShowLowDisk(await Task.Run(ReadDrives)); }
            finally { _diskCheckRunning = false; }
        }, "LowDisk");
    }

    private void ShowLowDisk(IReadOnlyList<DriveSpace> drives)
    {
        _nextDiskCheckUtc = DateTime.UtcNow + DiskCheckEvery;
        var due = LowDisk.Due(drives, LowDiskLimitGb, _settings.LowDiskToldOn, DateTime.Today);
        if (due.Count == 0 || !LowDiskNotice) return;
        if (IsHardwareNoticeVisible || !CanShowWeatherNotice()) { _nextDiskCheckUtc = DateTime.UtcNow + DiskRetry; return; }
        ShowCapsuleNotice(CapsuleNoticeKind.LowDisk, LowDisk.Text(due), seconds: 12);
        NotifyHardwareNotice();
        var told = new Dictionary<string, string>(_settings.LowDiskToldOn);
        foreach (var drive in due) told[drive.Name] = LowDisk.Day(DateTime.Today);
        UpdateSettings(s => s.LowDiskToldOn = told, SettingsApply.None);
    }

    private static List<DriveSpace> ReadDrives()
    {
        var drives = new List<DriveSpace>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                    drives.Add(new DriveSpace(drive.Name.TrimEnd('\\'), drive.AvailableFreeSpace, drive.TotalSize));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn("LowDisk", ex); }
        }
        return drives;
    }
}
