using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Email settings: ad filter, whether Outlook is watched and its extra folders. DataContext is the view model.</summary>
public partial class EmailSectionView : SettingsSectionBase
{
    private readonly System.Windows.Threading.DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private const string OtherProvider = "Other";
    private sealed record ImapRow(string Address, string Status);

    public EmailSectionView()
    {
        InitializeComponent();
        ProviderCombo.ItemsSource = ImapAccountPolicy.Presets.Select(p => p.Name).Append(OtherProvider).ToList();
        ProviderCombo.SelectedIndex = 0;
        Loaded += (s, e) => _statusTimer.Start();
        Unloaded += (s, e) => _statusTimer.Stop();
        _statusTimer.Tick += (s, e) => LoadImapList();
    }

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        {
            FilterAdsCheck.IsChecked = vm.Settings.FilterAds;
            WatchOutlookCheck.IsChecked = vm.Settings.EnableOutlookMail;
            OutlookFolderRows.Visibility = vm.Settings.EnableOutlookMail ? Visibility.Visible : Visibility.Collapsed;
            OnlyListedCheck.IsChecked = vm.Settings.OutlookOnlyListedFolders;
            var folders = vm.Settings.OutlookTrackedFolders ?? new();
            OnlyListedRow.Validation = vm.Settings.OutlookOnlyListedFolders && folders.Count == 0
                ? "No folders are listed, so no mail is watched. Add a folder below or turn this off." : "";
            FolderList.ItemsSource = folders.ToList();
            LoadImapList();
            NoFoldersText.Visibility = folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void LoadImapList()
    {
        var vm = ViewModel;
        if (vm == null) return;
        var rows = vm.Settings.ImapAccounts.Select(a => new ImapRow(a.Address, vm.ImapMail?.StatusOf(a.Address) is { Length: > 0 } s ? s : "Starting...")).ToList();
        ImapList.ItemsSource = rows;
        NoImapText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private ImapPreset? SelectedPreset => ImapAccountPolicy.Presets.FirstOrDefault(p => p.Name == ProviderCombo.SelectedItem as string);

    private void Provider_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (HostRow == null) return;
        var preset = SelectedPreset;
        HostRow.Visibility = preset == null ? Visibility.Visible : Visibility.Collapsed;
        HelpButton.Visibility = preset == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Help_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedPreset is { } preset)
            MochiDock.Services.ShellLauncher.OpenUri(preset.HelpUrl);
    }

    private void AddImap_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is not { } vm) return;
        var preset = SelectedPreset;
        string host = preset?.Host ?? HostBox.Text;
        int port = preset?.Port ?? (int.TryParse(PortBox.Text.Trim(), out int p) ? p : 0);
        var account = new ImapAccount { Address = AddressBox.Text, Host = host, Port = port, MarkAsRead = MarkReadCheck.IsChecked == true };
        AddImapButton.IsEnabled = false;
        ImapMessageText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
        ImapMessageText.Text = "Checking the login...";
        string problem;
        try { problem = await vm.AddImapAccountAsync(account, ImapPasswordBox.Password); }
        finally { AddImapButton.IsEnabled = true; }
        if (problem.Length == 0)
        {
            ImapPasswordBox.Clear();
            AddressBox.Clear();
            ImapMessageText.Text = "Account added. New mail will appear in the dock.";
        }
        else
        {
            ImapMessageText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "IslandWarningBrush");
            ImapMessageText.Text = problem;
        }
    }, "EmailSection");

    private string? _revokeUrl;

    private void RemoveImap_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string address } || ViewModel is not { } vm) return;
        // Read the account first: after removal its host (and so its provider) is gone.
        var account = vm.Settings.ImapAccounts.FirstOrDefault(a => ImapAccountPolicy.SameAccount(a, address));
        string error = vm.RemoveImapAccount(address);
        if (!string.IsNullOrEmpty(error))
        {
            _revokeUrl = null;
            RevokeText.Text = error;
            RevokeButton.Visibility = Visibility.Collapsed;
            RevokePanel.Visibility = Visibility.Visible;
            return;
        }
        if (account == null) return;
        _revokeUrl = ImapAccountPolicy.RevokeUrl(account);
        RevokeText.Text = ImapAccountPolicy.RemovedNotice(account);
        RevokeButton.Visibility = _revokeUrl == null ? Visibility.Collapsed : Visibility.Visible;
        RevokePanel.Visibility = Visibility.Visible;
    }

    private void Revoke_Click(object sender, RoutedEventArgs e)
    {
        if (_revokeUrl == null) return;
        MochiDock.Services.ShellLauncher.OpenUri(_revokeUrl);
    }

    private void RevokeDone_Click(object sender, RoutedEventArgs e)
    {
        RevokePanel.Visibility = Visibility.Collapsed;
        _revokeUrl = null;
    }

    private void FilterAds_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool filter = FilterAdsCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.FilterAds = filter, SettingsApply.MailFilter);
    }

    private void WatchOutlook_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool watch = WatchOutlookCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.EnableOutlookMail = watch, SettingsApply.OutlookFolders);
    }

    private void OnlyListed_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool only = OnlyListedCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.OutlookOnlyListedFolders = only, SettingsApply.OutlookFolders);
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e) => AddFolder();

    private void AddFolderBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        AddFolder();
        e.Handled = true;
    }

    private void AddFolder()
    {
        if (ViewModel == null) return;
        AddRow.Validation = "";
        if (string.IsNullOrWhiteSpace(AddFolderBox.Text)) return;
        if (!SettingsValidation.TryAddOutlookFolders(ViewModel.Settings.OutlookTrackedFolders, AddFolderBox.Text, out var folders, out var error))
        {
            AddRow.Validation = error ?? "";
            return;
        }
        AddFolderBox.Clear();
        ViewModel.UpdateSettings(x => x.OutlookTrackedFolders = folders, SettingsApply.OutlookFolders);
    }

    private void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not FrameworkElement { Tag: string name }) return;
        var folders = (ViewModel.Settings.OutlookTrackedFolders ?? new())
            .Where(f => !string.Equals(f, name, StringComparison.OrdinalIgnoreCase)).ToList();
        ViewModel.UpdateSettings(x => x.OutlookTrackedFolders = folders, SettingsApply.OutlookFolders);
    }
}
