using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Gaming settings. Writes go through <see cref="MainViewModel.UpdateSettings"/>. Display settings are on the Display page, gaming Do Not Disturb in Notifications.</summary>
public partial class GamingSectionView : SettingsSectionBase
{
    public GamingSectionView()
    {
        InitializeComponent();
    }

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        var settings = vm.Settings;
        {
            var screen = MultiMonitorHelper.GetTargetScreen(settings.TargetMonitor);
            var modes = new DisplayResolutionService().GetSupportedModes(screen?.DeviceName);
            _options = GamingResolutionOptions.Build(modes.Select(m => (m.Width, m.Height)));
            ClickThroughCheck.IsChecked = settings.EnableGamingClickThrough;
            SessionSummaryCheck.IsChecked = settings.EnableGameSessionSummary;
            LolStatsCheck.IsChecked = settings.EnableLolMatchStats;
            PubgCheck.IsChecked = settings.EnablePubgStats;
            if (!PubgNameBox.IsKeyboardFocused) PubgNameBox.Text = settings.PubgPlayerName ?? "";
            foreach (ComboBoxItem item in PubgPlatformCombo.Items)
                if ((item.Tag as string) == PubgStatsService.NormalizePlatform(settings.PubgPlatform)) { PubgPlatformCombo.SelectedItem = item; break; }
            PubgKeyStatus.Text = vm.HasPubgKey() ? "A key is saved." : "No key saved: PUBG stats stay off until you save one.";
            foreach (ComboBoxItem item in BreakCombo.Items)
                if ((item.Tag as string) == BreakReminder.NormalizeInterval(settings.BreakReminderMinutes).ToString()) { BreakCombo.SelectedItem = item; break; }
            if (!PingHostBox.IsKeyboardFocused) PingHostBox.Text = settings.PingHost ?? "1.1.1.1";
            if (!PingBackupBox.IsKeyboardFocused) PingBackupBox.Text = settings.PingBackupHosts ?? PingHosts.DefaultBackups;
            if (!OffsetSlider.IsMouseCaptureWithin) OffsetSlider.Value = settings.EffectiveGamingTopOffset;
            // The offset only applies to the Floating dock (MainWindow ignores it for Notch), so the row is off in Notch mode.
            OffsetRow.IsEnabled = !string.Equals(settings.DockStyle, "Notch", StringComparison.OrdinalIgnoreCase);
            if (!ProfilesPanel.IsKeyboardFocusWithin) RebuildProfiles();
            NotGameList.ItemsSource = settings.NotGameProcesses.ToList();
            RefreshShortcuts();
            RiotCheck.IsChecked = settings.EnableRiotSwitcher;
            RiotPanel.Visibility = settings.EnableRiotSwitcher ? Visibility.Visible : Visibility.Collapsed;
            if (settings.EnableRiotSwitcher) RefreshRiot();
        }
    }

    private IReadOnlyList<GamingResolutionOption> _options = Array.Empty<GamingResolutionOption>();

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool clickThrough = ClickThroughCheck.IsChecked == true, sessions = SessionSummaryCheck.IsChecked == true, lolStats = LolStatsCheck.IsChecked == true, pubg = PubgCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => { x.EnableGamingClickThrough = clickThrough; x.EnableGameSessionSummary = sessions; x.EnableLolMatchStats = lolStats; x.EnablePubgStats = pubg; },
            SettingsApply.Reposition | SettingsApply.CapsuleRefresh);
    }

    private void PingHost_LostFocus(object sender, RoutedEventArgs e) => CommitPingHost();

    private void PingHost_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitPingHost();
        e.Handled = true;
    }

    private void CommitPingHost()
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        PingHostRow.Validation = "";
        if (!SettingsValidation.TryNormalizePingHost(PingHostBox.Text, out string host))
        {
            PingHostRow.Validation = $"Use an IP address or a host name, for example 1.1.1.1. Keeping {ViewModel.Settings.PingHost}.";
            return;
        }
        PingHostBox.Text = host;
        if (!string.Equals(host, ViewModel.Settings.PingHost, StringComparison.Ordinal))
            ViewModel.UpdateSettings(x => x.PingHost = host, SettingsApply.None);
    }

    private void PingBackup_LostFocus(object sender, RoutedEventArgs e) => CommitPingBackups();

    private void PingBackup_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitPingBackups();
        e.Handled = true;
    }

    private void CommitPingBackups()
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        PingBackupRow.Validation = "";
        var hosts = PingHosts.Parse(PingBackupBox.Text, out var rejected);
        if (rejected.Count > 0)
        {
            PingBackupRow.Validation = $"Not an IP address or host name: {string.Join(", ", rejected)}. Keeping {ViewModel.Settings.PingBackupHosts}.";
            return;
        }
        string text = string.Join(", ", hosts);
        PingBackupBox.Text = text;
        if (!string.Equals(text, ViewModel.Settings.PingBackupHosts, StringComparison.Ordinal))
            ViewModel.UpdateSettings(x => x.PingBackupHosts = text, SettingsApply.None);
    }

    private void Break_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (BreakCombo.SelectedItem is ComboBoxItem { Tag: string tag } && int.TryParse(tag, out int minutes))
        {
            int interval = BreakReminder.NormalizeInterval(minutes);
            if (interval != ViewModel.Settings.BreakReminderMinutes) ViewModel.UpdateSettings(x => x.BreakReminderMinutes = interval);
        }
    }

    private void PubgName_LostFocus(object sender, RoutedEventArgs e) => CommitPubgName();

    private void PubgName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitPubgName();
        e.Handled = true;
    }

    private void CommitPubgName()
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        string name = PubgNameBox.Text.Trim();
        if (name.Length > 64) { PubgNameRow.Validation = "A PUBG name has at most 64 characters."; return; }
        PubgNameRow.Validation = "";
        if (!string.Equals(name, ViewModel.Settings.PubgPlayerName, StringComparison.Ordinal))
            ViewModel.UpdateSettings(x => x.PubgPlayerName = name);
    }

    private void PubgPlatform_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PubgPlatformCombo.SelectedItem is ComboBoxItem { Tag: string tag } && tag != ViewModel.Settings.PubgPlatform)
            ViewModel.UpdateSettings(x => x.PubgPlatform = PubgStatsService.NormalizePlatform(tag));
    }

    private void PubgSaveKey_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        PubgKeyRow.Validation = "";
        try
        {
            ViewModel.SavePubgKey(PubgKeyBox.Password);
            PubgKeyBox.Password = "";                     // never keep the key on screen after saving
            PubgKeyStatus.Text = "A key is saved.";
        }
        catch (Exception ex) when (ex is ArgumentException or System.IO.IOException)
        {
            PubgKeyRow.Validation = ex.Message;
        }
    }

    private void PubgRemoveKey_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        PubgKeyRow.Validation = "";
        try
        {
            ViewModel.RemovePubgKey();
            PubgKeyStatus.Text = "No key saved: PUBG stats stay off until you save one.";
        }
        catch (System.IO.IOException ex) { PubgKeyRow.Validation = ex.Message; }
    }

    private void ClearPlaytime_Click(object sender, RoutedEventArgs e) => ViewModel?.ClearPlaytime();

    private void ClearSessions_Click(object sender, RoutedEventArgs e) => ViewModel?.ClearGameSessions();

    private void Offset_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || Loading) return;
        double offset = SettingsValidation.ClampGamingOffset(OffsetSlider.Value);
        ViewModel?.UpdateSettings(x => x.GamingTopOffset = offset, SettingsApply.Reposition);
    }

    // ---- Per-game profiles: one row per game, built in code because the rows edit plain settings objects.
    private void RebuildProfiles()
    {
        var vm = ViewModel;
        if (vm == null) return;
        ProfilesPanel.Children.Clear();
        foreach (var profile in vm.Settings.GameProfiles.ToList())
        {
            var game = profile.Game;
            var card = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "IslandSubCardBackgroundBrush");
            card.SetResourceReference(Border.BorderBrushProperty, "IslandSubCardBorderBrush");
            var stack = new StackPanel();

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = new TextBlock { Text = game, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = game };
            title.SetResourceReference(TextBlock.StyleProperty, "SettingsRowLabel");
            var remove = new Button { Content = "Remove", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 3, 8, 3) };
            remove.SetResourceReference(Button.StyleProperty, "ActionButton");
            remove.Click += (s, e) => vm.RemoveGameProfile(game);
            Grid.SetColumn(remove, 1);
            header.Children.Add(title);
            header.Children.Add(remove);
            stack.Children.Add(header);

            var fields = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var resolution = ResolutionChoice(profile.Resolution);
            var click = MakeChoice(GameProfiles.NormalizeClickThrough(profile.ClickThrough), new[] { GameProfiles.Default, GameProfiles.On, GameProfiles.Off }, 96, "Click-through while this game runs");
            var notes = MakeChoice(GameProfiles.NormalizeNotifications(profile.Notifications), new[] { GameProfiles.Default, GameProfiles.Hold, GameProfiles.Allow }, 96, "Notifications while this game runs");
            fields.Children.Add(Labeled("Resolution while playing", resolution));
            fields.Children.Add(Labeled("Click-through", click));
            fields.Children.Add(Labeled("Notifications", notes));
            stack.Children.Add(fields);

            var message = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            message.SetResourceReference(TextBlock.StyleProperty, "CardCaptionText");
            message.SetResourceReference(TextBlock.ForegroundProperty, "IslandWarningBrush");
            stack.Children.Add(message);

            void Commit()
            {
                if (Loading) return;
                string text = ((resolution.SelectedItem as ComboBoxItem)?.Tag as string ?? "").Trim(), normalized = "", problem = "";
                message.Visibility = Visibility.Collapsed;
                if (text.Length > 0 && !ResolutionIsUsable(text, out normalized, out problem))
                {
                    message.Text = problem + " Keeping " + (string.IsNullOrEmpty(profile.Resolution) ? "no change" : profile.Resolution) + ".";
                    message.Visibility = Visibility.Visible;
                    return;
                }
                vm.SaveGameProfile(new GameProfile
                {
                    Game = game,
                    Resolution = text.Length == 0 ? "" : normalized,
                    ClickThrough = (string)click.SelectedItem,
                    Notifications = (string)notes.SelectedItem,
                });
            }
            resolution.SelectionChanged += (s, e) => Commit();
            click.SelectionChanged += (s, e) => Commit();
            notes.SelectionChanged += (s, e) => Commit();

            card.Child = stack;
            ProfilesPanel.Children.Add(card);
        }
    }

    // The profile's resolution list: "No change", then every size / shape this display offers (for example "FHD · 16:10 · 1728×1080").
    // A stored value this display does not offer stays visible as "Custom" so nothing is lost silently.
    private ComboBox ResolutionChoice(string? stored)
    {
        var box = new ComboBox { Width = 230, Margin = new Thickness(0, 0, 14, 0), ToolTip = "Resolution to switch to while this game runs. The display goes back to its previous resolution afterwards." };
        box.SetResourceReference(ComboBox.StyleProperty, "ModernDarkComboBox");
        box.Items.Add(new ComboBoxItem { Content = "No change", Tag = "" });
        foreach (var option in _options) box.Items.Add(new ComboBoxItem { Content = option.Label, Tag = option.Value });
        string current = (stored ?? "").Trim();
        if (current.Length > 0 && GamingResolutionOptions.Find(_options, current) == null)
            box.Items.Add(new ComboBoxItem { Content = $"Custom: {current}", Tag = current });
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => string.Equals((string)i.Tag, current, StringComparison.OrdinalIgnoreCase)) ?? box.Items[0];
        return box;
    }

    private static ComboBox MakeChoice(string selected, string[] values, double width, string tooltip)
    {
        var box = new ComboBox { Width = width, ItemsSource = values, SelectedItem = selected, ToolTip = tooltip, Margin = new Thickness(0, 0, 14, 0) };
        box.SetResourceReference(ComboBox.StyleProperty, "ModernDarkComboBox");
        return box;
    }

    private static StackPanel Labeled(string label, FrameworkElement control)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        var text = new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 2) };
        text.SetResourceReference(TextBlock.StyleProperty, "CardCaptionText");
        panel.Children.Add(text);
        panel.Children.Add(control);
        return panel;
    }

    // The resolution must be written as width x height and be one the target display offers (when the display's modes can be read).
    private bool ResolutionIsUsable(string text, out string normalized, out string problem)
    {
        normalized = ""; problem = "";
        if (!DisplayResolutionPolicy.TryParse(text, out int width, out int height))
        {
            problem = "Use width x height, for example 1920x1080.";
            return false;
        }
        var screen = MultiMonitorHelper.GetTargetScreen(ViewModel?.Settings.TargetMonitor);
        var modes = new DisplayResolutionService().GetSupportedModes(screen?.DeviceName);
        if (modes.Count > 0 && !modes.Any(m => m.Width == width && m.Height == height))
        {
            problem = $"This display does not offer {width}x{height}.";
            return false;
        }
        normalized = $"{width}x{height}";
        return true;
    }

    private void AddProfile_Click(object sender, RoutedEventArgs e) => AddProfile(ProfileNameBox.Text);

    private void ProfileName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        AddProfile(ProfileNameBox.Text);
        e.Handled = true;
    }

    private void AddCurrentGameProfile_Click(object sender, RoutedEventArgs e)
    {
        string name = ViewModel?.CurrentGameNameForProfile() ?? "";
        if (name.Length == 0)
        {
            ProfileAddRow.Validation = "No game is running right now. Start the game, or type its name.";
            return;
        }
        AddProfile(name);
    }

    private void AddProfile(string? name)
    {
        ProfileAddRow.Validation = "";
        string game = (name ?? "").Trim();
        if (ViewModel == null) return;
        if (game.Length == 0) { ProfileAddRow.Validation = "Enter the game's name."; return; }
        if (ViewModel.Settings.GameProfiles.Any(p => GameProfiles.Key(p.Game) == GameProfiles.Key(game))) { ProfileAddRow.Validation = "This game already has a profile."; return; }
        ProfileNameBox.Text = "";
        ViewModel.SaveGameProfile(new GameProfile { Game = game });
    }

    // ---- Games tab shortcuts ----
    private const string MatchByName = "Match by name";

    private void RefreshShortcuts()
    {
        // A box the user is typing in keeps its text.
        if (ShortcutPanel.IsKeyboardFocusWithin || ViewModel is not { } vm) return;
        ShortcutPanel.Children.Clear();
        var recorded = vm.RecordedGameNames();
        for (int i = 0; i < vm.Settings.GameShortcuts.Count; i++)
        {
            int index = i;
            var shortcut = vm.Settings.GameShortcuts[i];
            var name = new System.Windows.Controls.TextBox { Text = shortcut.Name, Width = 170, MaxLength = 60, ToolTip = shortcut.Path };
            name.SetResourceReference(StyleProperty, "ModernDarkTextBox");
            System.Windows.Automation.AutomationProperties.SetName(name, "Game name");
            name.LostFocus += (s, e) =>
            {
                var text = name.Text.Trim();
                if (text.Length > 0 && text != shortcut.Name) ChangeShortcuts(list => list[index].Name = text);
            };
            var match = new System.Windows.Controls.ComboBox { Width = 170, Margin = new Thickness(8, 0, 0, 0), ToolTip = "The name this game's playtime is recorded under" };
            match.SetResourceReference(StyleProperty, "ModernDarkComboBox");
            System.Windows.Automation.AutomationProperties.SetName(match, "Playtime recorded as");
            match.Items.Add(MatchByName);
            foreach (var known in recorded) match.Items.Add(known);
            if (shortcut.RecordedAs.Length > 0 && !recorded.Contains(shortcut.RecordedAs)) match.Items.Add(shortcut.RecordedAs);
            match.SelectedItem = shortcut.RecordedAs.Length > 0 ? shortcut.RecordedAs : MatchByName;
            match.SelectionChanged += (s, e) =>
            {
                if (match.SelectedItem is string chosen) ChangeShortcuts(list => list[index].RecordedAs = chosen == MatchByName ? "" : chosen);
            };

            var line = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            line.Children.Add(name);
            line.Children.Add(match);
            line.Children.Add(ShortcutButton("Up", index > 0, list => (list[index - 1], list[index]) = (list[index], list[index - 1])));
            line.Children.Add(ShortcutButton("Down", index < vm.Settings.GameShortcuts.Count - 1, list => (list[index + 1], list[index]) = (list[index], list[index + 1])));
            var iconBtn = new Button { Content = "Icon…", Margin = new Thickness(8, 0, 0, 0), ToolTip = string.IsNullOrEmpty(shortcut.IconPath) ? "Choose a custom icon" : shortcut.IconPath };
            iconBtn.SetResourceReference(StyleProperty, "ActionButton");
            iconBtn.Click += (_, _) =>
            {
                if (PickIcon() is { } file) ChangeShortcuts(list => list[index].IconPath = file);
            };
            line.Children.Add(iconBtn);
            if (!string.IsNullOrEmpty(shortcut.IconPath))
                line.Children.Add(ShortcutButton("Reset icon", true, list => list[index].IconPath = ""));
            line.Children.Add(ShortcutButton("Remove", true, list => list.RemoveAt(index)));
            ShortcutPanel.Children.Add(line);
        }
    }

    private Button ShortcutButton(string label, bool enabled, Action<List<GameShortcut>> change)
    {
        var button = new Button { Content = label, IsEnabled = enabled, Margin = new Thickness(8, 0, 0, 0) };
        button.SetResourceReference(StyleProperty, "ActionButton");
        button.Click += (s, e) => { System.Windows.Input.Keyboard.ClearFocus(); ChangeShortcuts(change); };
        return button;
    }

    private void ChangeShortcuts(Action<List<GameShortcut>> change)
    {
        ViewModel?.UpdateSettings(x => change(x.GameShortcuts));
        Refresh();
    }

    private void AddShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        ShortcutRow.Validation = "";
        if (vm.Settings.GameShortcuts.Count >= GameShortcuts.MaxShortcuts) { ShortcutRow.Validation = $"The tab holds {GameShortcuts.MaxShortcuts} games."; return; }
        // Keep a shortcut as picked (a .lnk or .url carries its own arguments) instead of following it to its target.
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose a game", Filter = "Games and shortcuts|*.exe;*.lnk;*.url", DereferenceLinks = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        var path = dialog.FileName;
        if (!GameShortcuts.IsLaunchable(path)) { ShortcutRow.Validation = "Choose an .exe or a shortcut."; return; }
        ChangeShortcuts(list => list.Add(new GameShortcut { Name = System.IO.Path.GetFileNameWithoutExtension(path), Path = path }));
    }

    private string? PickIcon()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose an icon", Filter = "Images and programs|*.png;*.jpg;*.jpeg;*.bmp;*.ico;*.exe" };
        return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FileName : null;
    }

    // ---- Riot account switcher ----
    private void RiotIcon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out RiotGame game) && PickIcon() is { } file) SetRiotIcon(game, file);
    }

    private void RiotIconReset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out RiotGame game)) SetRiotIcon(game, "");
    }

    private void SetRiotIcon(RiotGame game, string path)
    {
        ViewModel?.UpdateSettings(x => { if (game == RiotGame.Valorant) x.RiotValorantIconPath = path; else x.RiotLeagueIconPath = path; });
        RefreshRiot();
    }

    private void Riot_Click(object sender, RoutedEventArgs e)
    {
        bool on = RiotCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.EnableRiotSwitcher = on);
        RiotPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) RefreshRiot();
    }

    private void RefreshRiot()
    {
        Show(RiotGame.LeagueOfLegends, RiotLeagueText, RiotLeagueLaunch, RiotLeagueForget);
        Show(RiotGame.Valorant, RiotValorantText, RiotValorantLaunch, RiotValorantForget);
        RiotLeagueIconReset.Visibility = string.IsNullOrEmpty(ViewModel?.Settings.RiotLeagueIconPath) ? Visibility.Collapsed : Visibility.Visible;
        RiotValorantIconReset.Visibility = string.IsNullOrEmpty(ViewModel?.Settings.RiotValorantIconPath) ? Visibility.Collapsed : Visibility.Visible;

        static void Show(RiotGame game, TextBlock text, Button launch, Button forget)
        {
            var saved = RiotAccountService.Instance.SavedAt(game);
            text.Text = saved is { } at ? $"Saved {at:g}" : "Not saved";
            launch.IsEnabled = forget.IsEnabled = saved != null;
        }
    }

    private SettingRow RiotRow(RiotGame game) => game == RiotGame.Valorant ? RiotValorantRow : RiotLeagueRow;

    private void RiotSave_Click(object sender, RoutedEventArgs e) => RiotDo(sender, game => RiotAccountService.Instance.SaveCurrent(game));

    private void RiotForget_Click(object sender, RoutedEventArgs e) => RiotDo(sender, game => RiotAccountService.Instance.Forget(game));

    private void RiotDo(object sender, Func<RiotGame, string> action)
    {
        if (sender is not Button { Tag: string tag } || !Enum.TryParse(tag, out RiotGame game)) return;
        RiotRow(game).Validation = action(game);
        RefreshRiot();
    }

    private void RiotAdd_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        RiotAddButton.IsEnabled = false;
        try { RiotAddRow.Validation = await RiotAccountService.Instance.AddAnotherAsync(); }
        finally { RiotAddButton.IsEnabled = true; }
    }, "GamingSettings");

    private void RiotLaunch_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        if (sender is not Button { Tag: string tag } button || !Enum.TryParse(tag, out RiotGame game)) return;
        button.IsEnabled = false;
        try
        {
            RiotRow(game).Validation = await RiotAccountService.Instance.LaunchAsync(game);
            RefreshRiot();
        }
        finally { button.IsEnabled = true; }
    }, "GamingSettings");

    // ---- Not a game (user-excluded processes) ----
    private void AddNotGame_Click(object sender, RoutedEventArgs e) => AddNotGame(NotGameBox.Text);

    private void NotGame_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        AddNotGame(NotGameBox.Text);
        e.Handled = true;
    }

    private void MarkCurrentNotGame_Click(object sender, RoutedEventArgs e)
    {
        NotGameAddRow.Validation = "";
        if (ViewModel == null) return;
        if (!ViewModel.MarkCurrentGameAsNotGame())
        {
            NotGameAddRow.Validation = "No game is detected right now. Type a process name instead.";
            return;
        }
        NotGameList.ItemsSource = ViewModel.Settings.NotGameProcesses.ToList();
    }

    private void RemoveNotGame_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not Button { Tag: string proc }) return;
        ViewModel.RemoveNotGameProcess(proc);
        NotGameList.ItemsSource = ViewModel.Settings.NotGameProcesses.ToList();
    }

    private void AddNotGame(string? rawName)
    {
        NotGameAddRow.Validation = "";
        if (ViewModel == null) return;
        string normalized = GameDetectionPolicy.NormalizeProcessName(rawName);
        if (normalized.Length == 0)
        {
            NotGameAddRow.Validation = "Enter a process name, for example zen.";
            return;
        }
        if (!ViewModel.AddNotGameProcess(normalized))
        {
            NotGameAddRow.Validation = $"{normalized} is already excluded.";
            return;
        }
        NotGameBox.Text = "";
        NotGameList.ItemsSource = ViewModel.Settings.NotGameProcesses.ToList();
    }
}
