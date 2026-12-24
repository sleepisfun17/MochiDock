using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// Settings shared between PCs (Settings > Updates & Data > Link PCs), in the folder of My days and on its timer.
public partial class MainViewModel
{
    private SettingsLink? _settingsLink;
    private bool _settingsSyncing, _settingsSyncAgain;
    private DateTime? _settingsArrived;

    /// <summary>What the settings page says about the link.</summary>
    public string SettingsLinkStatus { get; private set; } = "";
    public bool SettingsAreLinked => _settings.MyDaysFolder.Length > 0 && _settings.LinkedGroups.Count > 0;

    /// <summary>Call before <see cref="ConfigureMyDays"/>, which starts the timer.</summary>
    public void ConfigureSettingsLink(SettingsLink link) => _settingsLink = link;

    /// <summary>The names of these groups that another PC shares already, and what kept the folder from being read ("" when nothing did).</summary>
    public async Task<(IReadOnlyList<string> Shared, string Problem)> FindLinkedAsync(IReadOnlyList<string> groups)
    {
        if (_settingsLink is not { } link || _settings.MyDaysFolder.Length == 0) return ([], "Choose a folder first.");
        await WaitForSettingsSync();
        string folder = _settings.MyDaysFolder;
        _settingsSyncing = true;
        try
        {
            var read = await Task.Run(() => link.Read(folder));
            return (LinkGroups.All.Where(g => groups.Contains(g.Id) && read.Others.Any(o => o.Groups.Contains(g.Id))).Select(g => g.Name).ToList(), read.Problem);
        }
        finally { _settingsSyncing = false; }
    }

    /// <summary>Starts sharing these groups, with the settings of the other PCs or with the ones here. Keeps a copy of the settings first.</summary>
    /// <returns>What went wrong; empty when they are linked.</returns>
    public async Task<string> LinkSettingsAsync(IReadOnlyList<string> groups, bool useOthers)
    {
        if (_settingsLink is not { } link) return "";
        await WaitForSettingsSync();
        string folder = _settings.MyDaysFolder;
        _settingsSyncing = true;
        try
        {
            var read = await Task.Run(() => link.Read(folder));
            if (read.Problem.Length > 0 || folder != _settings.MyDaysFolder) return read.Problem;
            await SettingsService.FlushAsync();
            BackupRestore.KeepSettings();
            var values = LinkGroups.Flatten(SettingsLink.Values(_settings, groups));
            foreach (var group in LinkGroups.Clean(groups)) link.State.Join(group, values, read.Others, useOthers, DateTimeOffset.UtcNow);
            link.SaveState();
            UpdateSettings(x => x.LinkedGroups = LinkGroups.Clean(x.LinkedGroups.Concat(groups)));
        }
        finally { _settingsSyncing = false; }
        await SyncSettingsAsync();
        return "";
    }

    /// <summary>Stops sharing a group. The settings stay as they are, here and on the other PCs.</summary>
    public void UnlinkSettings(string group)
    {
        UpdateSettings(x => x.LinkedGroups = x.LinkedGroups.Where(g => g != group).ToList());
        if (_settings.LinkedGroups.Count == 0) ForgetSettingsLink(_settings.MyDaysFolder);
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
        if (_settingsLink is not { } link) return;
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
                var read = await Task.Run(() => link.Read(folder));
                if (folder != _settings.MyDaysFolder || !SettingsAreLinked) continue;
                if (UserIsEditing()) break;   // the next look brings it
                var state = link.State;
                string before = state.ToFile("").ToText();
                var groups = _settings.LinkedGroups;
                foreach (var left in state.Groups.Except(groups).ToList()) state.Leave(left);
                var here = LinkGroups.Flatten(SettingsLink.Values(_settings, groups));
                // Chosen, but nothing is known about it (the file was lost, or a copy of the settings was restored): theirs, as when it was linked.
                foreach (var missing in groups.Except(state.Groups).ToList())
                    if (read.Problem.Length == 0) state.Join(missing, here, read.Others, useOthers: true, DateTimeOffset.UtcNow);
                state.Observe(here, DateTimeOffset.UtcNow);
                var changes = state.Merge(read.Others, SettingsLink.Usable, DateTimeOffset.UtcNow);
                if (changes.Count > 0)
                {
                    ApplyLinkedSettings(changes);
                    state.Applied(changes.Keys, LinkGroups.Flatten(SettingsLink.Values(_settings, groups)));
                    _settingsArrived = DateTime.Now;
                }
                if (changes.Count > 0 || state.ToFile("").ToText() != before) link.SaveState();
                string problem = read.Problem;
                if (read.Found)
                {
                    var mine = link.Mine();
                    string write = await Task.Run(() => link.Write(folder, mine));
                    if (write.Length > 0) problem = write;
                }
                // Let go of while it was written.
                if (folder != _settings.MyDaysFolder || !SettingsAreLinked) { await Task.Run(() => link.Remove(folder)); break; }
                int others = read.Others.Where(o => o.Groups.Any(groups.Contains)).Select(o => o.Pc).Distinct(StringComparer.OrdinalIgnoreCase).Count();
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
        SettingsLink.Apply(_settings, values);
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
