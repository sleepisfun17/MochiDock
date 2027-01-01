using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// The user's own days off, recommended leave days and work days (Settings > Calendar > My days), and their link between PCs. The list is
// in the settings, so it exports and has daily copies; MyDays.Use hands it to the calendar, the fasting plan and the tasks.
public partial class MainViewModel
{
    private static readonly TimeSpan MyDaysLinkEvery = TimeSpan.FromSeconds(20);
    private MyDaysLink? _myDaysLink;
    private DispatcherTimer? _myDaysTimer;
    private bool _myDaysSyncing, _myDaysSyncAgain;

    /// <summary>The list, deleted ones left out.</summary>
    public IReadOnlyList<MyDay> OwnDays => _settings.MyDays.Where(d => !d.Deleted).ToList();
    /// <summary>What the settings page says about the link.</summary>
    public string MyDaysLinkStatus { get; private set; } = "";

    public bool WeekdayTasksFollowMyDays
    {
        get => _settings.WeekdayTasksFollowMyDays;
        set { if (_settings.WeekdayTasksFollowMyDays == value) return; UpdateSettings(x => x.WeekdayTasksFollowMyDays = value); ShowMyDays(); OnPropertyChanged(); }
    }

    public void ConfigureMyDays(MyDaysLink link)
    {
        _myDaysLink = link;
        ShowMyDays();
        _myDaysTimer = new DispatcherTimer { Interval = MyDaysLinkEvery };
        _myDaysTimer.Tick += (_, _) => { SyncMyDays(); SyncSettings(); };
        LinkMyDaysNow();
    }

    /// <summary>Takes a list made by one of the <see cref="MyDays"/> changes, and passes it on to the linked PCs.</summary>
    public void ChangeMyDays(Func<IReadOnlyList<MyDay>, List<MyDay>> change)
    {
        SaveMyDays(MyDays.Clean(change(_settings.MyDays), DateTimeOffset.UtcNow));
        SyncMyDays();
    }

    /// <summary>The shared folder; empty ends the link and keeps the days.</summary>
    public void LinkMyDays(string folder)
    {
        folder = folder.Trim();
        if (folder != _settings.MyDaysFolder) LeaveSettingsFolder(_settings.MyDaysFolder);
        UpdateSettings(x => x.MyDaysFolder = folder);
        MyDaysLinkStatus = "";
        LinkMyDaysNow();
        OnPropertyChanged(nameof(MyDaysLinkStatus));
    }

    private void LinkMyDaysNow()
    {
        if (_myDaysTimer == null) return;
        StartClipboardLink();
        if (_settings.MyDaysFolder.Length == 0) { _myDaysTimer.Stop(); return; }
        _myDaysTimer.Start();
        SyncMyDays();
        SyncSettings();
    }

    private void SaveMyDays(List<MyDay> days)
    {
        if (days.SequenceEqual(_settings.MyDays)) return;
        UpdateSettings(x => x.MyDays = days);
        ShowMyDays();
    }

    private void ShowMyDays()
    {
        MyDays.Use(_settings.MyDays, _settings.WeekdayTasksFollowMyDays);
        OnPropertyChanged(nameof(OwnDays));
        RefreshCountdowns();
        FastingChanged?.Invoke();
    }

    private async void SyncMyDays()
    {
        string folder = _settings.MyDaysFolder;
        if (_myDaysLink is not { } link || folder.Length == 0) return;
        if (_myDaysSyncing) { _myDaysSyncAgain = true; return; }
        _myDaysSyncing = true;
        try
        {
            do
            {
                _myDaysSyncAgain = false;
                folder = _settings.MyDaysFolder;
                if (folder.Length == 0) break;
                var mine = _settings.MyDays;   // replaced on a change, never edited
                var result = await Task.Run(() => link.Sync(folder, mine));
                if (folder != _settings.MyDaysFolder) { _myDaysSyncAgain = true; continue; }   // linked elsewhere, or not any more
                // A day changed here in the meantime stays; the next round writes it.
                SaveMyDays(MyDays.Merge(_settings.MyDays, result.Days, DateTimeOffset.UtcNow));
                string status = result.Problem.Length > 0 ? result.Problem
                    : result.OtherPcs switch { 0 => "Linked. No other PC has joined yet.", 1 => "Linked with 1 other PC.", var n => $"Linked with {n} other PCs." };
                if (status != MyDaysLinkStatus) { MyDaysLinkStatus = status; OnPropertyChanged(nameof(MyDaysLinkStatus)); }
            }
            while (_myDaysSyncAgain);
        }
        catch (Exception ex) { AppLog.Warn("MyDays", ex); }
        finally { _myDaysSyncing = false; }
    }
}
