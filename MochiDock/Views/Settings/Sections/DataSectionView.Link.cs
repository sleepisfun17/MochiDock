using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using CheckBox = System.Windows.Controls.CheckBox;

namespace MochiDock.Views.Settings.Sections;

// Settings > Updates & Data > Link PCs. Until something is linked the ticks are only a choice; after that a tick shares its group at once.
public partial class DataSectionView
{
    private readonly HashSet<string> _linkChoice = LinkGroups.All.Where(g => g.Default).Select(g => g.Id).ToHashSet();
    private IReadOnlyList<string> _linkAsked = [];
    private INotifyPropertyChanged? _linkSource;
    private bool _linking;

    private void StartLink()
    {
        Loaded += (_, _) =>
        {
            if (_linkSource != null) _linkSource.PropertyChanged -= LinkSource_Changed;
            _linkSource = ViewModel;
            if (_linkSource != null) _linkSource.PropertyChanged += LinkSource_Changed;
        };
        Unloaded += (_, _) =>
        {
            if (_linkSource != null) _linkSource.PropertyChanged -= LinkSource_Changed;
            _linkSource = null;
            _linkAsked = [];
        };
    }

    private void LinkSource_Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SettingsLinkStatus)) ShowLink();
    }

    private IEnumerable<CheckBox> LinkChecks =>
        LinkGroupsPanel.Children.OfType<SettingRow>().Select(r => r.Content).OfType<CheckBox>();

    private void ShowLink()
    {
        if (ViewModel is not { } vm) return;
        string folder = vm.Settings.MyDaysFolder;
        var linked = vm.Settings.LinkedGroups;
        if (linked.Count > 0) { _linkChoice.Clear(); _linkChoice.UnionWith(linked); }
        UnlinkFolderBtn.Visibility = LinkClipboardRow.Visibility = LinkGroupsPanel.Visibility = folder.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LinkFolderBtn.Content = folder.Length > 0 ? "Change folder…" : "Choose folder…";
        LinkFolderText.Text = folder.Length > 0 ? folder : "Not linked.";
        foreach (var check in LinkChecks)
        {
            string id = (string)check.Tag;
            // Ticks belong to the habits, which are in Lists.
            bool possible = id != LinkRecords.Ticks || _linkChoice.Contains("lists") || _linkAsked.Contains("lists");
            check.IsChecked = possible && (_linkChoice.Contains(id) || _linkAsked.Contains(id));
            check.IsEnabled = possible && !_linking && _linkAsked.Count == 0;
        }
        LinkAskPanel.Visibility = _linkAsked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LinkStartRow.Visibility = linked.Count == 0 && _linkAsked.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LinkStartBtn.IsEnabled = !_linking && _linkChoice.Count > 0;
        LinkStatusText.Text = linked.Count > 0 ? vm.SettingsLinkStatus : "";
    }

    private void LinkFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder that all your PCs share" };
        string start = vm.Settings.MyDaysFolder is { Length: > 0 } now ? now : Environment.GetEnvironmentVariable("OneDrive") ?? "";
        if (System.IO.Directory.Exists(start)) dialog.InitialDirectory = start;
        if (dialog.ShowDialog(Window.GetWindow(this)) != true || string.IsNullOrWhiteSpace(dialog.FolderName)) return;
        _linkAsked = [];
        LinkFolderRow.Validation = "";
        vm.LinkMyDays(dialog.FolderName);
        ShowLink();
    }

    private void UnlinkFolder_Click(object sender, RoutedEventArgs e)
    {
        _linkAsked = [];
        LinkFolderRow.Validation = "";
        ViewModel?.LinkMyDays("");
        ShowLink();
    }

    private void LinkGroup_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm || sender is not CheckBox { Tag: string id } check) return;
        bool on = check.IsChecked == true;
        if (vm.Settings.LinkedGroups.Count == 0)
        {
            if (on) _linkChoice.Add(id); else _linkChoice.Remove(id);
            ShowLink();
        }
        else if (on) UiAsync.Fire(() => StartSharingAsync([id]), "DataSection");
        else
        {
            _linkChoice.Remove(id);
            vm.UnlinkSettings(id);
            ShowLink();
        }
    }

    private void LinkStart_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(() => StartSharingAsync(LinkGroups.Clean(_linkChoice)), "DataSection");

    /// <summary>Links at once when nobody shares these groups yet; otherwise asks whose settings to keep.</summary>
    private async Task StartSharingAsync(IReadOnlyList<string> groups)
    {
        if (ViewModel is not { } vm || _linking) return;
        LinkFolderRow.Validation = "";
        _linking = true;
        ShowLink();
        IReadOnlyList<string> shared = [];
        string problem;
        try { (shared, problem) = await vm.FindLinkedAsync(groups); }
        finally { _linking = false; }
        if (problem.Length > 0) { LinkFolderRow.Validation = "Not linked: " + problem; ShowLink(); return; }
        if (shared.Count == 0) { await FinishLinkAsync(groups, useOthers: true); return; }
        _linkAsked = groups;
        LinkAskText.Text = $"Another PC already shares {string.Join(", ", shared)}. Which settings should all linked PCs use? Habits, tasks and other records from both sides are kept either way.";
        ShowLink();
    }

    private void LinkUseTheirs_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(() => FinishLinkAsync(_linkAsked, useOthers: true), "DataSection");
    private void LinkUseMine_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(() => FinishLinkAsync(_linkAsked, useOthers: false), "DataSection");
    private void LinkCancel_Click(object sender, RoutedEventArgs e) { _linkAsked = []; ShowLink(); }

    private async Task FinishLinkAsync(IReadOnlyList<string> groups, bool useOthers)
    {
        if (ViewModel is not { } vm || groups.Count == 0 || _linking) return;
        _linkAsked = [];
        _linking = true;
        ShowLink();
        string problem;
        try { problem = await vm.LinkSettingsAsync(groups, useOthers); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { AppLog.Warn("SettingsLink", ex); problem = "A copy of your settings cannot be saved."; }
        finally { _linking = false; }
        LinkFolderRow.Validation = problem.Length > 0 ? "Not linked: " + problem : "";
        ShowLink();
    }
}
