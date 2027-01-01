using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextBox = System.Windows.Controls.TextBox;

namespace MochiDock.Views.Settings.Sections;

/// <summary>One line of the muted or notify list: the id that is saved and the name to show.</summary>
public sealed record ChatListEntry(string Key, string Display);

/// <summary>One row of the chat picker. <see cref="Listed"/> is the checkbox: silenced, or (with "only listed" on for its kind) notifying.</summary>
public sealed class ChatPickRow
{
    public WhatsAppChatEntry Chat { get; init; } = null!;
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Action { get; init; } = "";
    public bool Listed { get; set; }
}

/// <summary>WhatsApp (GOWA) settings. All writes go through <see cref="MainViewModel.UpdateSettings"/>; DataContext is the view model.</summary>
public partial class WhatsAppSectionView : SettingsSectionBase
{
    private int _readSyncRequest;
    // The read-sync line ("Last read receipt: 14:05 (3 min ago)") is refreshed every 15 s while the page is open.
    private readonly System.Windows.Threading.DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private void UpdateReadSyncStatus() { if (ViewModel is { } vm) ReadSyncStatusText.Text = vm.ReadSyncStatus(); }
    private readonly System.Windows.Threading.DispatcherTimer _linkTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private void UpdateLinkStatus()
    {
        if (ViewModel is not { } vm) return;
        LinkStatusText.Text = vm.WhatsAppLinkStatus;
        LinkStepsText.Visibility = vm.Settings.EnableWhatsApp && !vm.WhatsAppIsLinked ? Visibility.Visible : Visibility.Collapsed;
    }
    private IReadOnlyList<WhatsAppChatEntry> _pickerChats = Array.Empty<WhatsAppChatEntry>();
    private string _pickerMode = "";
    private int _pickerRequest;

    public WhatsAppSectionView()
    {
        InitializeComponent();
        Loaded += (s, e) => { _statusTimer.Start(); _linkTimer.Start(); UpdateReadSyncStatus(); UpdateLinkStatus(); };
        Unloaded += (s, e) => { _statusTimer.Stop(); _linkTimer.Stop(); };
        // The engine row follows downloads started elsewhere (startup, a mode change) through the same 3 s tick.
        _linkTimer.Tick += (s, e) => { UpdateLinkStatus(); UpdateEngineRow(); UpdateAliasRows(); };
        _statusTimer.Tick += (s, e) => UpdateReadSyncStatus();
    }

    // A box being edited keeps its text; everything else follows the settings.
    private static void SetText(TextBox box, string text) { if (!box.IsKeyboardFocused) box.Text = text; }

    // ---- Account names: one alias box per linked account. Rebuilt only when the linked accounts change, so typing is never interrupted.
    private string _aliasAccountsKey = "";

    private void UpdateAliasRows()
    {
        if (ViewModel is not { } vm) return;
        var accounts = vm.WhatsAppAccounts;
        string key = string.Join("|", accounts.Select(a => a.DeviceId + "=" + a.OwnLabel));
        if (key != _aliasAccountsKey && !AccountAliasPanel.IsKeyboardFocusWithin)
        {
            _aliasAccountsKey = key;
            AccountAliasPanel.Children.Clear();
            foreach (var (deviceId, ownLabel) in accounts)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                row.Children.Add(new TextBlock { Text = ownLabel, Width = 130, VerticalAlignment = VerticalAlignment.Center,
                                                 Style = (Style)FindResource("SettingsRowDescription"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = deviceId });
                var box = new TextBox { Width = 90, Tag = deviceId, MaxLength = WhatsAppAccountAlias.MaxLength, Style = (Style)FindResource("ModernDarkTextBox") };
                System.Windows.Automation.AutomationProperties.SetName(box, $"Short name for {ownLabel}");
                box.LostFocus += (s, e) => SaveAlias((TextBox)s);
                box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { SaveAlias((TextBox)s); Keyboard.ClearFocus(); } };
                row.Children.Add(box);
                AccountAliasPanel.Children.Add(row);
            }
        }
        AccountAliasRow.Visibility = accounts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var box in AccountAliasPanel.Children.OfType<StackPanel>().SelectMany(r => r.Children.OfType<TextBox>()))
            SetText(box, WhatsAppAccountAlias.Find(vm.Settings.WhatsAppAccountAliases, box.Tag as string) ?? "");
    }

    private void SaveAlias(TextBox box)
    {
        if (ViewModel is { } vm && box.Tag is string deviceId) vm.SetWhatsAppAccountAlias(deviceId, box.Text);
    }

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        var settings = vm.Settings;
        {
            EnableWhatsAppCheck.IsChecked = settings.EnableWhatsApp;
            WhereRow.IsEnabled = WhatsAppBody.IsEnabled = settings.EnableWhatsApp;
            WhereRow.Opacity = WhatsAppBody.Opacity = settings.EnableWhatsApp ? 1 : 0.45;
            bool remote = string.Equals(settings.GowaMode, "Remote", StringComparison.OrdinalIgnoreCase);
            LocalModeRadio.IsChecked = !remote;
            RemoteModeRadio.IsChecked = remote;
            if (remote) ServerExpander.IsExpanded = true;
            SetText(LocalPortBox, (settings.GowaPort > 0 ? settings.GowaPort : 3099).ToString());
            SetText(WebhookPortBox, (settings.WebhookPort > 0 ? settings.WebhookPort : 47823).ToString());
            SetText(RemoteUrlBox, settings.RemoteGowaUrl ?? "");
            var credentials = GowaCredentialStore.Load();
            SetText(RemoteUserBox, credentials?.User ?? "");
            if (!RemotePasswordBox.IsKeyboardFocused) RemotePasswordBox.Password = credentials?.Password ?? "";
            IgnoreArchivedCheck.IsChecked = settings.IgnoreArchivedChats;
            MuteGroupsCheck.IsChecked = settings.MuteAllWhatsAppGroups;
            UpdateAliasRows();

            var names = settings.WhatsAppChatNames;
            var muted = settings.MutedWhatsAppChatJids ?? new();
            MutedList.ItemsSource = muted.Select(k => new ChatListEntry(k, WhatsAppChatList.EntryLabel(k, names))).ToList();
            NoMutedText.Visibility = muted.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            OnlyListedCheck.IsChecked = settings.WhatsAppOnlyListedGroups;
            var allowed = settings.WhatsAppAllowedGroups ?? new();
            AllowedList.ItemsSource = allowed.Select(k => new ChatListEntry(k, WhatsAppChatList.EntryLabel(k, names))).ToList();
            OnlyPeopleCheck.IsChecked = settings.WhatsAppOnlyListedPeople;
            bool anyOnly = settings.WhatsAppOnlyListedGroups || settings.WhatsAppOnlyListedPeople;
            AllowedRow.Visibility = anyOnly ? Visibility.Visible : Visibility.Collapsed;
            AllowedWarning.Visibility = anyOnly && allowed.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            // What a tick means changes with those two switches, so an open picker redraws (only then: a redraw loses the scroll position).
            string pickerMode = $"{settings.WhatsAppOnlyListedGroups}/{settings.WhatsAppOnlyListedPeople}";
            if (pickerMode != _pickerMode) { _pickerMode = pickerMode; if (PickerPanel.Visibility == Visibility.Visible) RebuildPicker(); }

            UpdateModeVisibility(remote);
            UpdateRemoteWarning();
            UpdateLinkStatus();
            UpdateEngineRow();
        }
        _ = RefreshReadSyncUrlAsync();
    }

    private void UpdateModeVisibility(bool remote)
    {
        LocalPortRow.Visibility = remote ? Visibility.Collapsed : Visibility.Visible;
        foreach (var row in new FrameworkElement[] { RemoteUrlRow, RemoteUserRow, RemotePasswordRow, ReadSyncRow, ReadSyncSetupRow, ReadSyncStepsText, ReadSyncStatusText })
            row.Visibility = remote ? Visibility.Visible : Visibility.Collapsed;
        if (!remote) RemoteWarningText.Visibility = Visibility.Collapsed;
    }

    private void LocalModeRadio_Checked(object sender, RoutedEventArgs e) => ModeChosen("Local");
    private void RemoteModeRadio_Checked(object sender, RoutedEventArgs e) => ModeChosen("Remote");

    private void ModeChosen(string mode)
    {
        if (!IsLoaded || Loading) return;
        UpdateModeVisibility(mode == "Remote");
        CommitGowaConfig(mode);
        UpdateEngineRow();
    }

    private void GowaField_LostFocus(object sender, RoutedEventArgs e) => CommitGowaConfig();

    private void GowaField_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        CommitGowaConfig();
        e.Handled = true;
    }

    private void CommitGowaConfig(string? mode = null)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        var settings = ViewModel.Settings;
        bool changed = false;

        int newPort = settings.GowaPort;
        LocalPortRow.Validation = "";
        if (SettingsValidation.TryParsePort(LocalPortBox.Text, out int port)) { changed |= port != settings.GowaPort; newPort = port; }
        else LocalPortRow.Validation = $"Enter a port between {SettingsValidation.PortMin} and {SettingsValidation.PortMax}. Keeping {settings.GowaPort}.";

        int newWebhook = settings.WebhookPort;
        WebhookPortRow.Validation = "";
        if (SettingsValidation.TryParsePort(WebhookPortBox.Text, out int webhook)) { changed |= webhook != settings.WebhookPort; newWebhook = webhook; }
        else WebhookPortRow.Validation = $"Enter a port between {SettingsValidation.PortMin} and {SettingsValidation.PortMax}. Keeping {settings.WebhookPort}.";

        string newMode = mode ?? settings.GowaMode;
        changed |= !string.Equals(settings.GowaMode, newMode, StringComparison.Ordinal);

        string newRemote = settings.RemoteGowaUrl;
        string remote = SettingsValidation.TrimRemoteUrl(RemoteUrlBox.Text);
        if (!string.IsNullOrWhiteSpace(remote) && !string.Equals(remote, settings.RemoteGowaUrl, StringComparison.OrdinalIgnoreCase))
        {
            newRemote = remote;
            changed = true;
        }

        // The server login lives outside settings.json (DPAPI).
        var stored = GowaCredentialStore.Load();
        string user = RemoteUserBox.Text.Trim();
        string password = RemotePasswordBox.Password;
        if (!string.Equals(stored?.User ?? "", user, StringComparison.Ordinal) || !string.Equals(stored?.Password ?? "", password, StringComparison.Ordinal))
        {
            if (user.Length == 0)
            {
                if (GowaCredentialStore.ClearOrError() is { } err)
                {
                    RemoteWarningText.Text = "Could not delete saved WhatsApp login: " + err;
                    RemoteWarningText.Visibility = Visibility.Visible;
                    return;
                }
            }
            else GowaCredentialStore.Save(user, password);
            changed = true;
        }
        UpdateRemoteWarning();

        if (!changed) return;
        ViewModel.UpdateSettings(x => { x.GowaPort = newPort; x.WebhookPort = newWebhook; x.GowaMode = newMode; x.RemoteGowaUrl = newRemote; }, SettingsApply.Gowa);
    }

    private void UpdateRemoteWarning()
    {
        string url = RemoteUrlBox.Text.Trim();
        string? warning = null;
        if (SettingsValidation.ShouldWarnPublicAddress(url))
            warning = "This address is not on a private network or Tailscale. Do not expose GOWA to the internet.";
        else if (RemoteUserBox.Text.Trim().Length == 0)
            warning = "No login set: anyone who can reach this address can read your WhatsApp. Start the server with --basic-auth.";
        RemoteWarningText.Text = warning ?? "";
        RemoteWarningText.Visibility = warning == null || RemoteModeRadio.IsChecked != true ? Visibility.Collapsed : Visibility.Visible;
    }

    // The lookup resolves DNS, so it runs off the UI thread; only the newest request may update the box.
    private async System.Threading.Tasks.Task RefreshReadSyncUrlAsync()
    {
        var vm = ViewModel;
        if (vm == null) return;
        int request = ++_readSyncRequest;
        string url = "";
        try { url = await vm.GetReadSyncUrlAsync(); }
        catch (Exception ex) { AppLog.Warn("Settings", ex); }
        if (request == _readSyncRequest) ReadSyncUrlBox.Text = url;
    }

    private void CopyReadSync_Click(object sender, RoutedEventArgs e) => CopyFrom(CopyReadSyncBtn, "Copy", ReadSyncUrlBox.Text);

    private void CopyServerCommand_Click(object sender, RoutedEventArgs e) =>
        CopyFrom(CopyServerCommandBtn, "Copy server command", MochiDock.Core.ReadSyncServerCommand.Build(ReadSyncUrlBox.Text));

    private void CopyFrom(System.Windows.Controls.Button button, string label, string text) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        try
        {
            // The address needs the server's address and a route to it, so it can be empty.
            if (text.Length == 0) button.Content = "Enter the server address first";
            else
            {
                System.Windows.Clipboard.SetText(text);
                button.Content = "Copied ✓";
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", ex); // the clipboard can be locked by another app
            button.Content = "Clipboard busy";
        }
        await System.Threading.Tasks.Task.Delay(1800);
        button.Content = label;
    }, "WhatsAppSection");

    // A new secret invalidates the old address at once; the GOWA server must be given the new one.
    private void RegenerateToken_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (!MochiDock.Views.MochiDialog.Confirm(new MochiDock.Views.DialogSpec("Regenerate read-sync secret?",
                "The current read-sync address stops working until you give the new address to the GOWA server.",
                ConfirmText: "Create new secret", DefaultCancel: true), Window.GetWindow(this))) return;
        string token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        ViewModel.UpdateSettings(x => x.RemoteWebhookToken = token, SettingsApply.Gowa);
        _ = RefreshReadSyncUrlAsync();
    }

    private void EnableWhatsApp_Changed(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (!IsLoaded || Loading) return;
        bool on = EnableWhatsAppCheck.IsChecked == true;
        if (on && !string.Equals(ViewModel?.Settings.GowaMode, "Remote", StringComparison.OrdinalIgnoreCase) &&
            GowaInstaller.ResolveLocalExecutable() == null)
        {
            await DownloadLocalEngineWithFeedbackAsync();
        }
        ViewModel?.UpdateSettings(x => x.EnableWhatsApp = on, SettingsApply.Gowa);
    }, "WhatsAppSection");

    // True while this page downloads or removes the engine: both buttons stay disabled and the status line shows progress.
    private bool _engineBusy;

    private bool IsRemoteMode => string.Equals(ViewModel?.Settings.GowaMode, "Remote", StringComparison.OrdinalIgnoreCase);

    /// <summary>Status and buttons of the "Local engine" row. Remove is offered only for a downloaded copy that is not running.</summary>
    private void UpdateEngineRow()
    {
        if (ViewModel is not { } vm) return;
        bool remote = IsRemoteMode;
        var info = GowaInstaller.Inspect();
        bool inUse = vm.Settings.EnableWhatsApp && !remote && info.Source == GowaEngineSource.Downloaded;
        // Always shown, so the engine can be found (and fetched ahead of a switch to Local PC) in Remote mode too.
        DownloadEngineButton.IsEnabled = !_engineBusy && info.Source == GowaEngineSource.Missing;
        RemoveEngineButton.IsEnabled = !_engineBusy && info.HasDownloadedCopy && !inUse;
        if (!_engineBusy)
            EngineFileRow.Note = GowaInstaller.Describe(info, inUse)
                + (remote ? " Not used now: WhatsApp runs on the remote server (Where WhatsApp runs, above)." : "");
    }

    private void DownloadEngine_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        if (_engineBusy || ViewModel is not { } vm) return;
        if (!await DownloadLocalEngineWithFeedbackAsync()) return;
        // WhatsApp was waiting for the engine: start it now instead of at the next settings change or launch.
        if (vm.Settings.EnableWhatsApp && !IsRemoteMode)
        {
            try { await vm.RestartWhatsAppAsync(); }
            catch (Exception ex) { AppLog.Warn("Gowa", ex); }
        }
    }, "Gowa");

    private void RemoveEngine_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (_engineBusy) return;
        _engineBusy = true;
        UpdateEngineRow();
        EngineFileRow.Note = "Removing the local WhatsApp engine…";
        string? message = null;
        try
        {
            await GowaInstaller.RemoveDownloadedAsync();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Gowa", ex);
            message = "Could not remove the engine: it is still in use. Restart MochiDock and try again.";
        }
        finally
        {
            _engineBusy = false;
            UpdateEngineRow();   // here, so an unexpected failure cannot leave the row at "Removing…"
        }
        if (message != null) EngineFileRow.Note = message;
    }, "WhatsAppSection");

    /// <summary>Downloads the engine with progress on the engine row. Returns true when an engine is in place afterwards.</summary>
    private async Task<bool> DownloadLocalEngineWithFeedbackAsync()
    {
        if (_engineBusy) return false;
        _engineBusy = true;
        UpdateEngineRow();
        EngineFileRow.Note = "Downloading the local WhatsApp engine… 0%";
        // Progress<T> made on the UI thread reports back on it.
        var progress = new Progress<(long Done, long Total)>(p =>
        {
            if (!_engineBusy) return; // a late report must not overwrite the final status
            int pct = p.Total > 0 ? (int)(p.Done * 100 / p.Total) : 0;
            EngineFileRow.Note = $"Downloading the local WhatsApp engine… {pct}%";
        });
        string? failure = null;
        try
        {
            await GowaInstaller.EnsureInstalledAsync(progress);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Gowa", ex);
            failure = $"Could not download the WhatsApp engine: {ex.Message}";
        }
        finally
        {
            _engineBusy = false;
        }
        UpdateEngineRow();
        if (failure != null) EngineFileRow.Note = failure;
        return failure == null;
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool ignoreArchived = IgnoreArchivedCheck.IsChecked == true;
        bool muteGroups = MuteGroupsCheck.IsChecked == true;
        bool onlyListed = OnlyListedCheck.IsChecked == true;
        bool onlyPeople = OnlyPeopleCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => { x.IgnoreArchivedChats = ignoreArchived; x.MuteAllWhatsAppGroups = muteGroups; x.WhatsAppOnlyListedGroups = onlyListed; x.WhatsAppOnlyListedPeople = onlyPeople; }, SettingsApply.Gowa);
    }

    private void UnmuteChat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string jid }) ViewModel?.UnmuteWhatsAppChat(jid);
    }

    private void RemoveAllowed_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string entry }) ViewModel?.RemoveAllowedWhatsAppGroup(entry);
    }

    // ---- Chat picker: the server's chat list, ticked once instead of waiting for a popup from each chat ----

    private void OpenPicker_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (PickerPanel.Visibility == Visibility.Visible) { PickerPanel.Visibility = Visibility.Collapsed; return; }
        PickerPanel.Visibility = Visibility.Visible;
        await LoadPickerAsync();
    }, "WhatsAppSection");

    private string? _pickerError;

    private async System.Threading.Tasks.Task LoadPickerAsync()
    {
        var vm = ViewModel;
        if (vm == null) return;
        int request = ++_pickerRequest;
        _pickerError = null;
        PickerButton.IsEnabled = false;
        PickerReloadBtn.IsEnabled = false;
        PickerTickAllBtn.IsEnabled = false;
        PickerClearAllBtn.IsEnabled = false;
        PickerStatus.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
        PickerStatus.Text = "Loading your chats…";
        IReadOnlyList<WhatsAppChatEntry> chats = Array.Empty<WhatsAppChatEntry>();
        try { chats = await vm.LoadWhatsAppChatsAsync(); }
        catch (Exception ex) { AppLog.Warn("Settings", ex); _pickerError = ex.Message; }
        finally
        {
            if (request == _pickerRequest)
            {
                PickerButton.IsEnabled = true;
                PickerReloadBtn.IsEnabled = true;
                PickerTickAllBtn.IsEnabled = true;
                PickerClearAllBtn.IsEnabled = true;
            }
        }
        if (request != _pickerRequest) return;
        _pickerChats = chats;
        RebuildPicker();
    }

    private WhatsAppChatKind PickerKind => PickGroups.IsChecked == true ? WhatsAppChatKind.Groups : PickPeople.IsChecked == true ? WhatsAppChatKind.People : WhatsAppChatKind.All;

    private IReadOnlyList<WhatsAppChatEntry> ShownChats() => WhatsAppChatList.Filter(_pickerChats, PickerSearch.Text, PickerKind);

    private void RebuildPicker()
    {
        var vm = ViewModel;
        if (vm == null) return;
        bool severalAccounts = _pickerChats.Select(c => c.DeviceId).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;
        var rows = ShownChats().Select(chat =>
        {
            var parts = new List<string> { chat.IsGroup ? "Group" : "Person" };
            if (severalAccounts && chat.AccountName.Length > 0) parts.Add(chat.AccountName);
            if (chat.LastMessageUtc is { } last) parts.Add(Ago(last));
            if (chat.Archived) parts.Add("archived");
            return new ChatPickRow
            {
                Chat = chat,
                Title = WhatsAppChatList.DisplayName(chat),
                Detail = string.Join(" · ", parts),
                Action = vm.WhatsAppPickerUsesNotifyList(chat.IsGroup) ? "notify" : "silence",
                Listed = vm.IsWhatsAppChatListed(chat),
            };
        }).ToList();
        PickerList.ItemsSource = rows;
        if (!string.IsNullOrEmpty(_pickerError))
        {
            PickerStatus.SetResourceReference(TextBlock.ForegroundProperty, "IslandNegativeBrush");
            PickerStatus.Text = $"Could not load chats: {_pickerError}";
        }
        else
        {
            PickerStatus.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
            PickerStatus.Text = _pickerChats.Count == 0
                ? "No chats came back. Check that the server is connected (see Connection above), then press Reload."
                : $"{rows.Count} of {_pickerChats.Count} chats. A tick means silence, or notify for a kind that is set to only notify for listed chats.";
        }
    }

    private static string Ago(DateTime utc)
    {
        var age = DateTime.UtcNow - utc;
        if (age < TimeSpan.FromHours(1)) return Math.Max(1, (int)age.TotalMinutes) + " min ago";
        if (age < TimeSpan.FromDays(1)) return (int)age.TotalHours + " h ago";
        return (int)age.TotalDays + " d ago";
    }

    private void PickerSearch_Changed(object sender, TextChangedEventArgs e) { if (IsLoaded && _pickerChats.Count > 0) RebuildPicker(); }
    private void PickerKind_Changed(object sender, RoutedEventArgs e) { if (IsLoaded && _pickerChats.Count > 0) RebuildPicker(); }
    private void PickerReload_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (sender is System.Windows.Controls.Button button) await MochiDock.Controls.RefreshFeedback.RunAsync(button, LoadPickerAsync);
        else await LoadPickerAsync();
    }, "WhatsAppSection");
    private void PickerClose_Click(object sender, RoutedEventArgs e) => PickerPanel.Visibility = Visibility.Collapsed;

    private void PickerChat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ChatPickRow row }) ViewModel?.SetWhatsAppChatsListed(new[] { row.Chat }, row.Listed);
    }

    private void PickerTickAll_Click(object sender, RoutedEventArgs e) => TickShown(true);
    private void PickerClearAll_Click(object sender, RoutedEventArgs e) => TickShown(false);

    private void TickShown(bool listed)
    {
        ViewModel?.SetWhatsAppChatsListed(ShownChats(), listed);
        RebuildPicker();
    }

    private void OpenQr_Click(object sender, RoutedEventArgs e) => ViewModel?.WhatsApp.OpenDashboard();

    private void Reconnect_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm && sender is System.Windows.Controls.Button button) await MochiDock.Controls.RefreshFeedback.RunAsync(button, vm.RetryIntegrations);
    }, "WhatsAppSection");
}
