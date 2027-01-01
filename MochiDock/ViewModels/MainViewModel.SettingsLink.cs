using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// Settings shared between PCs (Settings > Updates & Data > Link PCs), in the folder of My days and on its timer.
public partial class MainViewModel
{
    private SettingsLink? _settingsLink, _recordsLink;
    private bool _settingsSyncing, _settingsSyncAgain;
    private DateTime? _settingsArrived;

    /// <summary>What the settings page says about the link.</summary>
    public string SettingsLinkStatus { get; private set; } = "";
    public bool SettingsAreLinked => _settings.MyDaysFolder.Length > 0 && _settings.LinkedGroups.Count > 0;

    /// <summary>Call before <see cref="ConfigureMyDays"/>, which starts the timer.</summary>
    /// <param name="records">The link of the tasks, habit ticks, fasting records and prayer log.</param>
    public void ConfigureSettingsLink(SettingsLink link, SettingsLink records)
    {
        (_settingsLink, _recordsLink) = (link, records);
        // A task ticked just before the PC is turned off should still reach the others.
        _recordsChanged = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _recordsChanged.Tick += (_, _) => { _recordsChanged.Stop(); SyncSettings(); };
        _tasksService.TasksChanged += SyncRecordsSoon;
    }

    /// <summary>The names of these groups that another PC shares already, and what kept the folder from being read ("" when nothing did).</summary>
    public async Task<(IReadOnlyList<string> Shared, string Problem)> FindLinkedAsync(IReadOnlyList<string> groups)
    {
        if (_settingsLink is not { } link || _settings.MyDaysFolder.Length == 0) return ([], "Choose a folder first.");
        await WaitForSettingsSync();
        string folder = _settings.MyDaysFolder;
        _settingsSyncing = true;
        try
        {
            // Tasks and other records are not asked about: those of both sides are kept.
            var read = await Task.Run(() => link.Read(folder));
            return (LinkGroups.All.Where(g => !LinkRecords.IsRecord(g.Id) && groups.Contains(g.Id) && read.Others.Any(o => o.Groups.Contains(g.Id))).Select(g => g.Name).ToList(), read.Problem);
        }
        finally { _settingsSyncing = false; }
    }

    /// <summary>Starts sharing these groups, with the settings of the other PCs or with the ones here. Keeps a copy of the settings first.</summary>
    /// <returns>What went wrong; empty when they are linked.</returns>
    public async Task<string> LinkSettingsAsync(IReadOnlyList<string> groups, bool useOthers)
    {
        if (_settingsLink is not { } link || _recordsLink is not { } records) return "";
        await WaitForSettingsSync();
        var (settingGroups, recordGroups) = (groups.Where(g => !LinkRecords.IsRecord(g)).ToList(), groups.Where(LinkRecords.IsRecord).ToList());
        string folder = _settings.MyDaysFolder;
        _settingsSyncing = true;
        try
        {
            var read = await Task.Run(() => link.Read(folder));
            var readRecords = recordGroups.Count > 0 ? await Task.Run(() => records.Read(folder)) : read;
            string problem = read.Problem.Length > 0 ? read.Problem : readRecords.Problem.Length > 0 ? readRecords.Problem : RecordsProblem(recordGroups);
            if (problem.Length > 0 || folder != _settings.MyDaysFolder) return problem;
            if (settingGroups.Count > 0)
            {
                await SettingsService.FlushAsync();
                BackupRestore.KeepSettings();
                var values = SettingsHere(settingGroups);
                foreach (var group in settingGroups) link.State.Join(group, values, read.Others, useOthers, DateTimeOffset.UtcNow);
                link.SaveState();
            }
            if (recordGroups.Contains(LinkRecords.Tasks))
            {
                await _tasksService.FlushAsync();
                BackupRestore.KeepTasks(_tasksService);
            }
            if (recordGroups.Contains(LinkRecords.Fasting))
            {
                _fastingService.KeepCopy();
                WorshipLink.DropOwnPlan(_fastingService.Data, readRecords.Others.Where(o => o.Groups.Contains(LinkRecords.Fasting)), DateTime.Today);
            }
            if (recordGroups.Contains(LinkRecords.Prayers)) PrayerLog.KeepCopy();
            if (recordGroups.Contains(LinkRecords.DayLog)) DayLog.KeepCopy();
            // Their state is made by the sync that follows, as for any group it does not know.
            foreach (var group in recordGroups) records.State.Leave(group);
            UpdateSettings(x => x.LinkedGroups = LinkGroups.Clean(x.LinkedGroups.Concat(groups)));
        }
        finally { _settingsSyncing = false; }
        await SyncSettingsAsync();
        return "";
    }

    /// <summary>Stops sharing a group. The settings stay as they are, here and on the other PCs.</summary>
    public void UnlinkSettings(string group)
    {
        UpdateSettings(x => x.LinkedGroups = LinkGroups.Clean(x.LinkedGroups.Where(g => g != group)));
        if (LinkedOf(records: false).Count == 0) Forget(_settingsLink, _settings.MyDaysFolder);
        if (LinkedOf(records: true).Count == 0) Forget(_recordsLink, _settings.MyDaysFolder);
        if (_settings.LinkedGroups.Count == 0) { SetSettingsLinkStatus(""); _settingsArrived = null; }
        SyncSettings();
    }

    /// <summary>The folder is changed or let go: what was known belongs to the old one, and the new one starts with a choice again.</summary>
    private void LeaveSettingsFolder(string folder)
    {
        if (folder.Length == 0 || _settings.LinkedGroups.Count == 0) return;
        UpdateSettings(x => x.LinkedGroups = new());
        ForgetSettingsLink(folder);
    }

    private void ForgetSettingsLink(string folder)
    {
        SetSettingsLinkStatus("");
        _settingsArrived = null;
        Forget(_settingsLink, folder);
        Forget(_recordsLink, folder);
    }

    private static void Forget(SettingsLink? link, string folder)
    {
        if (link == null) return;
        foreach (var group in link.State.Groups.ToList()) link.State.Leave(group);
        link.SaveState();
        if (folder.Length > 0) _ = Task.Run(() => link.Remove(folder));
    }

    private async Task WaitForSettingsSync() { while (_settingsSyncing) await Task.Delay(50); }

    private void SyncSettings() => _ = SyncSettingsAsync();

    private async Task SyncSettingsAsync()
    {
        if (_settingsLink is not { } link || !SettingsAreLinked) return;
        if (_settingsSyncing) { _settingsSyncAgain = true; return; }
        _settingsSyncing = true;
        try
        {
            do
            {
                _settingsSyncAgain = false;
                string folder = _settings.MyDaysFolder;
                JoinSameHabits();
                var settings = await SyncOneAsync(link, folder, new(false, SettingsHere, SettingsLink.Usable, ApplyLinkedSettings, SettingsService.SavedAsync));
                if (settings == null) continue;
                var records = _recordsLink is { } other ? await SyncOneAsync(other, folder, new(true, RecordsHere, RecordUsable, ApplyLinkedRecords, RecordsSavedAsync)) : new([], "");
                if (records == null) continue;
                int others = settings.Others.Concat(records.Others).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                string problem = settings.Problem.Length > 0 ? settings.Problem : records.Problem;
                SetSettingsLinkStatus(problem.Length > 0 ? problem : (others switch
                {
                    0 => "Linked. No other PC shares these yet.", 1 => "Linked with 1 other PC.", var n => $"Linked with {n} other PCs.",
                }) + (_settingsArrived is { } at ? $" Last change from another PC: {at:HH:mm}." : ""));
            }
            while (_settingsSyncAgain);
        }
        catch (Exception ex) { AppLog.Warn("SettingsLink", ex); }
        finally { _settingsSyncing = false; }
    }

    /// <summary>What a link shares: how it is read, checked, changed and saved.</summary>
    private sealed record LinkSource(bool Records, Func<IReadOnlyList<string>, Dictionary<string, string>> Here, Func<string, string, bool> Usable,
        Action<IReadOnlyDictionary<string, string?>> Apply, Func<Task<bool>> SavedAsync);
    private sealed record LinkResult(IReadOnlyList<string> Others, string Problem);

    private List<string> LinkedOf(bool records) => _settings.LinkedGroups.Where(g => LinkRecords.IsRecord(g) == records).ToList();

    /// <summary>One look at the folder: takes what others changed and passes on what changed here. Null when it is no longer linked.</summary>
    private async Task<LinkResult?> SyncOneAsync(SettingsLink link, string folder, LinkSource source)
    {
        if (LinkedOf(source.Records).Count == 0) return new([], "");
        var read = await Task.Run(() => link.Read(folder));
        var groups = LinkedOf(source.Records);
        if (folder != _settings.MyDaysFolder || groups.Count == 0) return null;
        // What is changed here goes out, but the next look brings what others changed.
        bool editing = UserIsEditing();
        IReadOnlyList<LinkFile> incoming = editing ? [] : read.Others;
        var state = link.State;
        foreach (var left in state.Groups.Except(groups).ToList()) state.Leave(left);
        if (source.Records && RecordsProblem(groups) is { Length: > 0 } unreadable) return new([], unreadable);
        string problem = read.Problem;
        var here = source.Here(groups);
        if (source.Records && BringBackLost(state, here)) here = source.Here(groups);
        var now = DateTimeOffset.UtcNow;   // after the look at the ticks: at midnight the day that is too old must not look unticked
        // Chosen, but nothing is known about it (the file was lost, or a copy of the settings was restored): theirs, as when it was linked.
        foreach (var missing in groups.Except(state.Groups).ToList())
            if (problem.Length == 0) state.Join(missing, here, read.Others, useOthers: true, now);
        var files = source.Records ? LinkRecords.Prepare(state, incoming, now) : incoming;
        state.Observe(here, now);
        var changes = state.Merge(files, source.Usable, now);
        if (source.Records) LinkRecords.DropDeletedParts(state);
        if (changes.Count > 0)
        {
            source.Apply(changes);
            state.Applied(changes.Keys, source.Here(groups));
            _settingsArrived = DateTime.Now;
        }
        if (source.Records && read.Found && problem.Length == 0 && !editing) _recordsSynced = true;
        await link.SaveStateAfterAsync(source.SavedAsync);
        if (read.Found)
        {
            var mine = link.Mine();
            string write = await Task.Run(() => link.Write(folder, mine));
            if (write.Length > 0) problem = write;
        }
        // Let go of while it was written.
        if (folder != _settings.MyDaysFolder || LinkedOf(source.Records).Count == 0) { await Task.Run(() => link.Remove(folder)); return null; }
        return new(read.Others.Where(o => o.Groups.Any(groups.Contains)).Select(o => o.Pc).ToList(), problem);
    }

    private Dictionary<string, string> SettingsHere(IReadOnlyList<string> groups) => LinkGroups.Flatten(SettingsLink.Values(_settings, groups));

    private void SetSettingsLinkStatus(string status)
    {
        if (status == SettingsLinkStatus) return;
        SettingsLinkStatus = status;
        OnPropertyChanged(nameof(SettingsLinkStatus));
    }

    /// <summary>Typing, or dragging something: a page that refills itself would take that away.</summary>
    private static bool UserIsEditing() =>
        Keyboard.FocusedElement is TextBoxBase or PasswordBox || Mouse.LeftButton == MouseButtonState.Pressed;

    /// <summary>
    /// Takes changed settings over and refreshes what shows them. Unlike <see cref="ApplyImportedSettings"/> it leaves alone what no shared
    /// setting reaches: WhatsApp's server, the mail accounts, a prayer sound that plays, the weather and the alert timers.
    /// </summary>
    private void ApplyLinkedSettings(IReadOnlyDictionary<string, string?> changes)
    {
        var groups = changes.Keys.Select(LinkGroups.Of).ToHashSet();
        var values = LinkGroups.Rebuild(SettingsLink.Values(_settings, groups.OfType<string>()), changes);
        var habits = _settings.Habits.ToList();
        SettingsLink.Apply(_settings, values);
        if (values.ContainsKey(nameof(_settings.Habits))) KeepHabitTicks(habits);
        SaveSettings();

        var effects = SettingsApply.CapsuleRefresh;
        if (groups.Contains("look"))
        {
            effects |= SettingsApply.Theme;
            CapsuleScrollSpeed = _settings.CapsuleScrollSpeed;
            ApplyCapsuleTheme(_settings.CapsuleTheme);
            if (values.ContainsKey(nameof(_settings.DockStyle)) || values.ContainsKey(nameof(_settings.DockVisibilityMode))) effects |= SettingsApply.Reposition;
        }
        if (groups.Contains("shortcuts")) effects |= SettingsApply.Hotkey;
        if (groups.Contains("notifications"))
        {
            SyncWatchedApps();
            ApplyMailFilter();
            _aiUsageService.AlertsEnabled = _settings.EnableAiUsageAlerts;
        }
        _hardwareService.NetworkUnit = TaskbarStyle.ParseNetworkUnit(_settings.TaskbarNetworkUnit);
        PruneSuppressedNotifications();
        RefreshMascotMood();
        OnPropertyChanged(nameof(CompactCapsuleText));
        RaiseCapsuleStateChanged();
        if (groups.Contains("calendar"))
        {
            if (values.ContainsKey(nameof(_settings.PrayerCalculationMethod))) _ = UpdatePrayerLocationAndScheduleAsync();
            else _ = UpdatePrayerScheduleAsync();
        }
        ShowReplacedSettings(effects);
        AppLog.Info("SettingsLink", $"Took {changes.Count} change(s) from another PC.");
    }
}
