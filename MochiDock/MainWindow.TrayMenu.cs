using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using MochiDock.Services;

namespace MochiDock;

public partial class MainWindow
{
    private void ShowModernTrayMenu()
    {
        try
        {
            if (_windowClosed) return;
            _trayContextMenu = CreateModernTrayMenu();
            _trayContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            _trayContextMenu.PlacementTarget = this;

            // Bring main window handle to foreground so clicking outside smoothly dismisses popup
            var helper = new WindowInteropHelper(this);
            SetForegroundWindow(helper.Handle);

            _trayContextMenu.IsOpen = true;
            _ = RefreshStartupStateAsync();
        }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("Window", ex); }
    }

    private async Task RefreshStartupStateAsync()
    {
        try
        {
            bool startWithWindows = await StartupService.RefreshAsync();
            if (_windowClosed) return;
            _viewModel.RecordStartWithWindows(startWithWindows);
            // The menu was built before the logon task was read; an open menu's check follows the answer.
            if (_trayStartupItem != null) _trayStartupItem.Icon = CreateTrayCheck(startWithWindows);
        }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("Window", ex); }
    }

    // Right-click on the taskbar readout: opens the block's card, flips Left/Right side, jumps to settings, or hides the clicked block.
    private void ShowTaskbarWidgetMenu(MochiDock.Core.TaskbarBlockKind? kind)
    {
        try
        {
            var itemStyle = (Style)FindResource("ModernTrayMenuItemStyle");
            var sepStyle = (Style)FindResource("ModernTraySeparatorStyle");
            var menu = new ContextMenu { Style = (Style)FindResource("ModernTrayMenuStyle") };
            MenuItem Item(string header, string? icon, Action act)
            {
                var item = new MenuItem { Header = header, Style = itemStyle };
                if (icon != null) item.Icon = CreateTrayIcon(icon);
                item.Click += (s, e) => act();
                return item;
            }

            if (kind is { } k)
            {
                var (openLabel, openIcon, hideLabel) = k switch
                {
                    MochiDock.Core.TaskbarBlockKind.System => ("Open Stats", "NavGauge", "Hide CPU and GPU"),
                    MochiDock.Core.TaskbarBlockKind.MemoryDisk => ("Open Stats", "NavGauge", "Hide memory and disk"),
                    MochiDock.Core.TaskbarBlockKind.Network => ("Open Stats", "NavGauge", "Hide network"),
                    MochiDock.Core.TaskbarBlockKind.Prayer => ("Open Prayer", "NavMoon", "Hide prayer"),
                    MochiDock.Core.TaskbarBlockKind.Weather => ("Open Weather", "NavWeather", "Hide weather"),
                    MochiDock.Core.TaskbarBlockKind.Batteries => ("Open Battery", "NavGauge", "Hide device batteries"),
                    _ => ("Open Stats", "NavGauge", "Hide block"),
                };
                menu.Items.Add(Item(openLabel, openIcon, () => OpenFromTaskbar(k)));
                if (k == MochiDock.Core.TaskbarBlockKind.Batteries)
                    menu.Items.Add(Item("Refresh device batteries", null, () => _viewModel.Battery.RefreshDevices()));
                if (k == MochiDock.Core.TaskbarBlockKind.Prayer)
                {
                    var alertMenu = new MenuItem { Header = "Alert style", Style = itemStyle };
                    string curStyle = _viewModel.Taskbar.PrayerAlertStyle;
                    foreach (var (label, value) in new[] { ("Tinted pill", "Pill"), ("Tinted pill (pulsing)", "PillPulse"), ("Text only", "TextOnly") })
                    {
                        var sub = new MenuItem { Header = label, IsCheckable = true, IsChecked = string.Equals(curStyle, value, StringComparison.OrdinalIgnoreCase), Style = itemStyle };
                        string captured = value;
                        sub.Click += (_, _) => _viewModel.Taskbar.PrayerAlertStyle = captured;
                        alertMenu.Items.Add(sub);
                    }
                    menu.Items.Add(alertMenu);

                    var altMenu = new MenuItem { Header = "Alternate remaining", Style = itemStyle };
                    int curAlt = _viewModel.Taskbar.PrayerAlternateSeconds;
                    foreach (var (label, seconds) in new[] { ("Off", 0), ("5s", 5), ("10s", 10), ("15s", 15), ("30s", 30) })
                    {
                        var sub = new MenuItem { Header = label, IsCheckable = true, IsChecked = curAlt == seconds, Style = itemStyle };
                        int captured = seconds;
                        sub.Click += (_, _) => _viewModel.Taskbar.PrayerAlternateSeconds = captured;
                        altMenu.Items.Add(sub);
                    }
                    menu.Items.Add(altMenu);
                }

                var targetZone = _viewModel.Taskbar.GetBlockZone(k) == MochiDock.Core.TaskbarZone.Left
                    ? MochiDock.Core.TaskbarZone.Right
                    : MochiDock.Core.TaskbarZone.Left;
                menu.Items.Add(Item(targetZone == MochiDock.Core.TaskbarZone.Left ? "Move to the left side" : "Move to the right side", "NavFx",
                    () => _viewModel.Taskbar.SetBlockZone(k, targetZone)));

                menu.Items.Add(new Separator { Style = sepStyle });
                if (k == MochiDock.Core.TaskbarBlockKind.Prayer)
                    menu.Items.Add(Item("Prayer settings…", "NavMoon", () => App.OpenSettings(MochiDock.Core.SettingsSections.Location)));
                else if (k == MochiDock.Core.TaskbarBlockKind.Weather)
                    menu.Items.Add(Item("Weather settings…", "NavWeather", () => App.OpenSettings(MochiDock.Core.SettingsSections.Location)));
                else if (k is MochiDock.Core.TaskbarBlockKind.System or MochiDock.Core.TaskbarBlockKind.MemoryDisk or MochiDock.Core.TaskbarBlockKind.Network or MochiDock.Core.TaskbarBlockKind.Batteries)
                    menu.Items.Add(Item("Hardware settings…", "NavGauge", () => App.OpenSettings(MochiDock.Core.SettingsSections.Hardware)));
                menu.Items.Add(Item("Taskbar settings…", "NavGear", () => App.OpenSettings(MochiDock.Core.SettingsSections.Taskbar)));
                menu.Items.Add(Item("Settings…", "NavGear", () => App.OpenSettings()));
                menu.Items.Add(new Separator { Style = sepStyle });
                menu.Items.Add(Item(hideLabel, null, () => _viewModel.Taskbar.HideBlock(k)));
            }
            else
            {
                menu.Items.Add(Item("Taskbar settings…", "NavGear", () => App.OpenSettings(MochiDock.Core.SettingsSections.Taskbar)));
                menu.Items.Add(Item("Settings…", "NavGear", () => App.OpenSettings()));
            }

            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.PlacementTarget = this;
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            menu.IsOpen = true;
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Window", logEx); }
    }

    private static FrameworkElement CreateTrayIcon(string assetName, double size = 16)
    {
        string? key = assetName switch
        {
            "music.png" => "NavMusic", "desktop.png" => "NavMonitor",
            "zap.png" => "NavGauge", "whatsapp.png" => "NavMessage", "pin.png" => "NavPin",
            _ when assetName.StartsWith("Nav", StringComparison.Ordinal) => assetName,   // a theme icon key (NavGear, NavMoon, ...)
            _ => null
        };
        if (key is not null && Application.Current.TryFindResource(key) is FrameworkElement vector)
        {
            vector.Width = vector.Height = size;
            return vector;
        }
        return new System.Windows.Controls.Image
        {
            Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/Icons/{assetName}", UriKind.Absolute)),
            Width = size,
            Height = size,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };
    }

    private static TextBlock CreateTrayCheck(bool isChecked)
    {
        var tb = new TextBlock
        {
            Text = isChecked ? "✓" : "",
            FontWeight = FontWeights.Bold,
            FontSize = 12
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "IslandAccentBrush");
        return tb;
    }

    private ContextMenu? _headerContextMenu;

    private void ExpandedHeader_MouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            if (_windowClosed) return;
            var itemStyle = (Style)FindResource("ModernTrayMenuItemStyle");
            var sepStyle = (Style)FindResource("ModernTraySeparatorStyle");
            var menu = new ContextMenu { Style = (Style)FindResource("ModernTrayMenuStyle") };

            MenuItem Item(string header, string? icon, Action act)
            {
                var item = new MenuItem { Header = header, Style = itemStyle };
                if (icon != null) item.Icon = CreateTrayIcon(icon);
                item.Click += (_, _) => act();
                return item;
            }
            MenuItem Check(string header, bool isOn, Action act)
            {
                var item = new MenuItem { Header = header, Icon = CreateTrayCheck(isOn), Style = itemStyle };
                item.Click += (_, _) => act();
                return item;
            }

            System.Windows.Controls.Button? tabButton = null;
            bool insideTabPanel = false;
            for (var cur = e.OriginalSource as DependencyObject; cur != null && !ReferenceEquals(cur, ExpandedHeaderBar); cur = System.Windows.Media.VisualTreeHelper.GetParent(cur))
            {
                if (tabButton == null && cur is System.Windows.Controls.Button btn && !ReferenceEquals(btn, HeaderMoreButton))
                    tabButton = btn;
                if (cur is MochiDock.Controls.OverflowTabPanel)
                {
                    insideTabPanel = true;
                    break;
                }
            }

            if (insideTabPanel && tabButton != null)
            {
                string? tabName = System.Windows.Automation.AutomationProperties.GetName(tabButton);
                if (string.IsNullOrWhiteSpace(tabName)) tabName = tabButton.ToolTip as string;
                var tabDef = MochiDock.Core.HeaderTabOrder.All.FirstOrDefault(t =>
                    !string.IsNullOrEmpty(tabName) && string.Equals(t.Label, tabName, StringComparison.OrdinalIgnoreCase));

                if (tabDef != null && tabDef.Id != MochiDock.Core.HeaderTabId.Prayer)
                {
                    menu.Items.Add(Item($"Hide \"{tabDef.Label}\" tab", null, () => HideHeaderTab(tabDef.SettingPropertyName)));
                }
                menu.Items.Add(Item("Tab settings…", "NavGear", () => App.OpenSettings(MochiDock.Core.SettingsSections.Tabs)));
            }
            else
            {
                menu.Items.Add(CreateSnoozeMenu(itemStyle));
                string privacyKey = _viewModel.Settings.EnablePrivacyScreenHotkey &&
                    MochiDock.Core.HotkeyParser.TryParse(_viewModel.Settings.PrivacyScreenHotkey, out var pk, out _) ? $" ({pk.Text})" : "";
                menu.Items.Add(Item("Privacy screen" + privacyKey, "NavMonitor", () => _privacyScreen.Activate(_viewModel)));
                menu.Items.Add(Check("Pin dock open", _viewModel.IsPinned, TogglePinDockOpen));
                menu.Items.Add(Item("Reset dock to top center", null, ResetDockToTopCenter));
                menu.Items.Add(new Separator { Style = sepStyle });
                menu.Items.Add(CreateMonitorSubmenu(itemStyle, "Move to monitor"));
                menu.Items.Add(Item("Settings…", "NavGear", () => App.OpenSettings()));
            }

            menu.Closed += (_, _) => { if (ReferenceEquals(_headerContextMenu, menu)) _headerContextMenu = null; };
            _headerContextMenu = menu;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.PlacementTarget = ExpandedHeaderBar;
            menu.IsOpen = true;
            e.Handled = true;
        }
        catch (Exception ex) { AppLog.Warn("Window", ex); }
    }

    private void HideHeaderTab(string settingProperty)
    {
        var vmProp = typeof(MochiDock.ViewModels.MainViewModel).GetProperty(settingProperty);
        if (vmProp != null && vmProp.PropertyType == typeof(bool) && vmProp.CanWrite)
        {
            vmProp.SetValue(_viewModel, false);
            return;
        }
        var prop = typeof(MochiDock.Models.AppSettings).GetProperty(settingProperty);
        if (prop == null || prop.PropertyType != typeof(bool)) return;
        _viewModel.UpdateSettings(x => prop.SetValue(x, false), MochiDock.ViewModels.SettingsApply.None);
    }

    private void TogglePinDockOpen()
    {
        _viewModel.IsPinned = !_viewModel.IsPinned;
        if (!_viewModel.IsPinned || _viewModel.IsExpanded) return;
        _viewModel.PrepareHoverExpand();
        _viewModel.IsExpanded = true;
        ActivateForKeyboard();
    }

    private void ResetDockToTopCenter()
    {
        _viewModel.UpdateSettings(x => x.IslandHorizontalRatio = null);
        PositionWindow();
        EnsureWindowTopmost();
        _viewModel.PrepareHoverExpand();
        _viewModel.IsExpanded = true;
        ActivateForKeyboard();
    }

    private MenuItem CreateMonitorSubmenu(Style itemStyle, string header = "Monitor")
    {
        var monitorMenu = new MenuItem { Header = header, Icon = CreateTrayIcon("NavMonitor"), Style = itemStyle };
        var settings = _viewModel.Settings;
        foreach (var m in MultiMonitorHelper.GetAllMonitors())
        {
            bool isCurrent = m.DeviceName.Equals(settings.TargetMonitor, StringComparison.OrdinalIgnoreCase) ||
                             (string.IsNullOrEmpty(settings.TargetMonitor) && m.IsPrimary);
            var item = new MenuItem { Header = m.DisplayLabel, Icon = CreateTrayCheck(isCurrent), Style = itemStyle };
            item.Click += (_, _) => SwitchMonitor(m);
            monitorMenu.Items.Add(item);
        }
        return monitorMenu;
    }

    // "Start with Windows" in the open tray menu, so its check can follow the logon task once it has been read.
    private MenuItem? _trayStartupItem;

    // The tray menu (rebuilt on every right-click, so labels and checks show the current state). Its words are the Settings window's:
    // the update (only while one is known), open, dock, notifications, privacy, display, settings, exit.
    private ContextMenu CreateModernTrayMenu()
    {
        var menu = new ContextMenu { Style = (Style)FindResource("ModernTrayMenuStyle") };
        var itemStyle = (Style)FindResource("ModernTrayMenuItemStyle");
        var sepStyle = (Style)FindResource("ModernTraySeparatorStyle");
        var settings = _viewModel.Settings;
        void Sep() => menu.Items.Add(new Separator { Style = sepStyle });
        MenuItem Item(string header, string? icon, Action onClick)
        {
            var item = new MenuItem { Header = header, Style = itemStyle };
            if (icon != null) item.Icon = CreateTrayIcon(icon);
            item.Click += (s, e) => onClick();
            return item;
        }
        MenuItem Check(string header, bool isOn, Action onClick)
        {
            var item = new MenuItem { Header = header, Icon = CreateTrayCheck(isOn), Style = itemStyle };
            item.Click += (s, e) => onClick();
            return item;
        }
        MenuItem Sub(string header, string? icon)
        {
            var item = new MenuItem { Header = header, Style = itemStyle };
            if (icon != null) item.Icon = CreateTrayIcon(icon);
            return item;
        }

        // Update first, so a known release is never buried.
        if (_viewModel.Updates.HasUpdate)
        {
            var updateItem = new MenuItem { Header = _viewModel.Updates.TrayText, Icon = CreateTrayIcon("NavDownload"), Style = itemStyle };
            updateItem.Click += async (s, e) => await _viewModel.Updates.FromTrayAsync();
            menu.Items.Add(updateItem);
            Sep();
        }

        // Open
        menu.Items.Add(Item("Show dock", "dango.png", OpenDock));
        menu.Items.Add(Item("Media", "NavMusic", () => { _viewModel.ShowMedia(); ActivateForKeyboard(); }));
        menu.Items.Add(Item("Stats", "NavGauge", () => { _viewModel.ShowHardware(); ActivateForKeyboard(); }));
        if (settings.ShowGamesTab)
            menu.Items.Add(Item("Games", "NavGames", () => { _viewModel.ShowGames(); ActivateForKeyboard(); }));
        if (settings.ShowQuickControlsTab)
            menu.Items.Add(Item("Controls", "NavSliders", () => { _viewModel.ShowQuickControls(); ActivateForKeyboard(); }));
        menu.Items.Add(Item("Control Center", "NavSliders", () => ToggleControlCenterFlyout(anchorToTray: false)));
        bool waEnabled = settings.EnableWhatsApp;
        menu.Items.Add(Item(MochiDock.Core.OnboardingPolicy.WhatsAppTrayHeader(waEnabled), "NavMessage", () =>
        {
            if (MochiDock.Core.OnboardingPolicy.ShouldOpenWhatsAppSettings(waEnabled)) App.OpenSettings(MochiDock.Core.SettingsSections.WhatsApp);
            else _viewModel.WhatsApp.OpenDashboard();
        }));
        Sep();

        // Everyday actions (matches Quick Settings top row)
        menu.Items.Add(CreateSnoozeMenu(itemStyle));
        string privacyKey = settings.EnablePrivacyScreenHotkey && MochiDock.Core.HotkeyParser.TryParse(settings.PrivacyScreenHotkey, out var pk, out _) ? $" ({pk.Text})" : "";
        menu.Items.Add(Item("Privacy screen" + privacyKey, "NavMonitor", () => _privacyScreen.Activate(_viewModel)));
        menu.Items.Add(Check("Pin dock open", _viewModel.IsPinned, TogglePinDockOpen));
        menu.Items.Add(Item("Reset dock to top center", null, ResetDockToTopCenter));
        Sep();

        // Dock submenu
        var dockMenu = Sub("Dock", "NavPin");
        var visibility = Sub("Dock visibility", "NavPin");
        var currentVis = MochiDock.Core.DockVisibilityPolicy.Parse(settings.DockVisibilityMode);
        visibility.Items.Add(Check("Always visible", currentVis == MochiDock.Core.DockVisibilityMode.Always, () => _viewModel.ApplyDockVisibilityMode("Always")));
        visibility.Items.Add(Check("Auto-hide", currentVis == MochiDock.Core.DockVisibilityMode.AutoHide, () => _viewModel.ApplyDockVisibilityMode("AutoHide")));
        visibility.Items.Add(Check("Auto-hide when maximized", currentVis == MochiDock.Core.DockVisibilityMode.AutoHideMaximized, () => _viewModel.ApplyDockVisibilityMode("AutoHideMaximized")));
        visibility.Items.Add(Check("Mascot only", currentVis == MochiDock.Core.DockVisibilityMode.MascotOnly, () => _viewModel.ApplyDockVisibilityMode("MascotOnly")));
        visibility.Items.Add(Check("Minimal dot", currentVis == MochiDock.Core.DockVisibilityMode.MinimalDot, () => _viewModel.ApplyDockVisibilityMode("MinimalDot")));
        dockMenu.Items.Add(visibility);
        var themeMenu = Sub("Theme", "NavTheme");
        string currentTheme = MochiDock.Core.ThemePolicy.Normalize(settings.CapsuleTheme);
        themeMenu.Items.Add(Check("Default", currentTheme == MochiDock.Core.ThemePolicy.Default, () => _viewModel.ApplyCapsuleTheme(MochiDock.Core.ThemePolicy.Default)));
        themeMenu.Items.Add(Check("Hojicha", currentTheme == MochiDock.Core.ThemePolicy.Hojicha, () => _viewModel.ApplyCapsuleTheme(MochiDock.Core.ThemePolicy.Hojicha)));
        themeMenu.Items.Add(Check("Kuro Night", currentTheme == MochiDock.Core.ThemePolicy.KuroNight, () => _viewModel.ApplyCapsuleTheme(MochiDock.Core.ThemePolicy.KuroNight)));
        themeMenu.Items.Add(Check("Penguin", currentTheme == MochiDock.Core.ThemePolicy.Penguin, () => _viewModel.ApplyCapsuleTheme(MochiDock.Core.ThemePolicy.Penguin)));
        themeMenu.Items.Add(Check("Matcha", currentTheme == MochiDock.Core.ThemePolicy.Matcha, () => _viewModel.ApplyCapsuleTheme(MochiDock.Core.ThemePolicy.Matcha)));
        dockMenu.Items.Add(themeMenu);
        dockMenu.Items.Add(Check("Show mascot", _viewModel.ShowMascot, () => _viewModel.ShowMascot = !_viewModel.ShowMascot));
        dockMenu.Items.Add(Check("Pin stats to capsule", _viewModel.IsStatsPinnedToCapsule, () => _viewModel.IsStatsPinnedToCapsule = !_viewModel.IsStatsPinnedToCapsule));
        dockMenu.Items.Add(Check("Desktop companion", settings.EnableDesktopCompanion, () => _viewModel.UpdateSettings(x => x.EnableDesktopCompanion = !x.EnableDesktopCompanion, MochiDock.ViewModels.SettingsApply.Companion)));
        dockMenu.Items.Add(Check("Control Center tray icon", _viewModel.ShowControlCenterTrayIcon, () => _viewModel.ShowControlCenterTrayIcon = !_viewModel.ShowControlCenterTrayIcon));
        menu.Items.Add(dockMenu);

        // Alerts submenu
        var alertsMenu = Sub("Alerts", "NavBell");
        alertsMenu.Items.Add(Check("Notification sounds", _viewModel.EnableSounds, () => _viewModel.EnableSounds = !_viewModel.EnableSounds));
        alertsMenu.Items.Add(Check("Do not disturb while gaming", settings.EnableGamingDnd, () => _viewModel.UpdateSettings(x => x.EnableGamingDnd = !x.EnableGamingDnd, MochiDock.ViewModels.SettingsApply.CapsuleRefresh)));
        alertsMenu.Items.Add(Check("Event and task reminders", settings.EnableAgendaReminders, () => _viewModel.UpdateSettings(x => x.EnableAgendaReminders = !x.EnableAgendaReminders)));
        menu.Items.Add(alertsMenu);

        // Privacy submenu
        var privacyMenu = Sub("Privacy", "NavMonitor");
        privacyMenu.Items.Add(Check("Exclude from screen capture", _viewModel.ExcludeFromScreenCapture, () => _viewModel.ExcludeFromScreenCapture = !_viewModel.ExcludeFromScreenCapture));
        privacyMenu.Items.Add(Check("Hide in full-screen apps", _viewModel.HideInFullscreen, () => _viewModel.HideInFullscreen = !_viewModel.HideInFullscreen));
        menu.Items.Add(privacyMenu);

        // Display submenu: Monitor + Resolution
        var displayMenu = Sub("Display", "NavMonitor");
        var monitorMenu = CreateMonitorSubmenu(itemStyle);
        displayMenu.Items.Add(monitorMenu);
        displayMenu.Items.Add(CreateResolutionMenu(itemStyle, sepStyle));
        menu.Items.Add(displayMenu);
        Sep();

        // Settings
        menu.Items.Add(Item("Settings…", "NavGear", () => App.OpenSettings()));
        var settingsSections = Sub("Open settings section", "NavGear");
        settingsSections.Items.Add(Item("Mascot", null, () => App.OpenSettings(MochiDock.Core.SettingsSections.Mascot)));
        settingsSections.Items.Add(Item("Capsule", null, () => App.OpenSettings(MochiDock.Core.SettingsSections.Capsule)));
        settingsSections.Items.Add(Item("Taskbar", null, () => App.OpenSettings(MochiDock.Core.SettingsSections.Taskbar)));
        settingsSections.Items.Add(Item("Gaming", null, () => App.OpenSettings(MochiDock.Core.SettingsSections.Gaming)));
        settingsSections.Items.Add(Item("Shortcuts", null, () => App.OpenSettings(MochiDock.Core.SettingsSections.Shortcuts)));
        settingsSections.Items.Add(Item("Health", null, () => App.OpenSettings(MochiDock.Core.SettingsSections.Health)));
        settingsSections.Items.Add(Item("Updates & Data", null, () => App.OpenSettings(MochiDock.Core.SettingsSections.Data)));
        menu.Items.Add(settingsSections);
        // Registering or removing the logon task takes a moment, so the item is disabled meanwhile.
        var startupItem = Check("Start with Windows", settings.StartWithWindows, () => { });
        startupItem.Click += async (s, e) =>
        {
            startupItem.IsEnabled = false;
            try { _viewModel.RecordStartWithWindows(await StartupService.ToggleAsync()); }
            catch (Exception ex) { MochiDock.Views.MochiDialog.Notify("Couldn't change Start with Windows", ex.Message); }
            finally { startupItem.IsEnabled = true; }
        };
        _trayStartupItem = startupItem;
        menu.Items.Add(startupItem);
        var files = Sub("Files", "NavTray");
        files.Items.Add(Item("Reload settings", null, async () =>
        {
            try { await _viewModel.ReloadSettingsAsync(); PositionWindow(); }
            catch (Exception ex) { MochiDock.Views.MochiDialog.Notify("Couldn't reload settings", ex.Message); }
        }));
        files.Items.Add(Item("Show settings file", null, () => RevealInExplorer(SettingsService.SettingsFilePath)));
        files.Items.Add(Item("Open data folder", null, () => RevealInExplorer(MochiDock.Services.AppDataPaths.Local)));
        menu.Items.Add(files);
        Sep();

        var exitItem = new MenuItem
        {
            Header = "Exit",
            Icon = new TextBlock { Text = "✕", FontSize = 11, Foreground = (System.Windows.Media.Brush)FindResource("IslandRedBrush"), FontWeight = FontWeights.Bold },
            Style = itemStyle
        };
        exitItem.Click += (s, e) => Application.Current.Shutdown();
        menu.Items.Add(exitItem);
        menu.Closed += (s, e) => { if (ReferenceEquals(_trayStartupItem, startupItem)) _trayStartupItem = null; };
        return menu;
    }

    // "Snooze notifications", or "Notifications snoozed until 18:00" while a snooze runs (NotificationSnooze.TrayLabel).
    // Resume is offered only while a snooze runs.
    private MenuItem CreateSnoozeMenu(Style itemStyle)
    {
        MenuItem Action(string header, Action act)
        {
            var item = new MenuItem { Header = header, Style = itemStyle };
            item.Click += (s, e) => act();
            return item;
        }
        var until = _viewModel.NotificationsSnoozedUntil;
        var snooze = new MenuItem
        {
            Header = MochiDock.Core.NotificationSnooze.TrayLabel(until, DateTime.Now),
            Icon = CreateTrayIcon("NavMoon"),
            Style = itemStyle
        };
        snooze.Items.Add(Action("1 hour", () => _viewModel.SnoozeNotifications(TimeSpan.FromHours(1))));
        snooze.Items.Add(Action("8 hours", () => _viewModel.SnoozeNotifications(TimeSpan.FromHours(8))));
        if (until != null) snooze.Items.Add(Action("Resume notifications", () => _viewModel.SnoozeNotifications(TimeSpan.Zero)));
        return snooze;
    }

    // Native and gaming come from the dock monitor's own modes, so another PC shows its own sizes, never this one's.
    private MenuItem CreateResolutionMenu(Style itemStyle, Style sepStyle)
    {
        var resolution = new MenuItem { Header = "Resolution", Icon = CreateTrayIcon("NavFx"), Style = itemStyle };
        var targets = GetResolutionTargets();
        void Add((int Width, int Height) size, string label)
        {
            var item = new MenuItem
            {
                Header = label,
                Icon = CreateTrayCheck(targets.Current is { } cur && cur.Width == size.Width && cur.Height == size.Height),
                Style = itemStyle
            };
            item.Click += (s, e) =>
            {
                var screen = MultiMonitorHelper.GetTargetScreen(_viewModel.Settings.TargetMonitor);
                if (_resolutionService.ApplyResolution(size.Width, size.Height, screen?.DeviceName))
                {
                    PositionWindow();
                    ShowResolutionNotice(label);
                    _viewModel.NotifyResolutionChanged();
                }
            };
            resolution.Items.Add(item);
        }
        if (targets.Native is { } native)
            Add(native, MochiDock.Core.DisplayResolutionPolicy.FormatLabel(native.Width, native.Height, isNative: true));
        if (targets.Gaming is { } gaming && gaming != targets.Native)
            Add(gaming, MochiDock.Core.DisplayResolutionPolicy.FormatLabel(gaming.Width, gaming.Height) + " Gaming");

        var s = _viewModel.Settings;
        string toggleKey = s.EnableResolutionHotkey && MochiDock.Core.HotkeyParser.TryParse(s.ResolutionHotkey, out var key, out _) ? $" ({key.Text})" : "";
        var toggle = new MenuItem { Header = "Toggle resolution" + toggleKey, Style = itemStyle };
        toggle.Click += (_, _) => ToggleResolutionFromHotkey();
        if (resolution.Items.Count > 0) resolution.Items.Add(new Separator { Style = sepStyle });
        resolution.Items.Add(toggle);
        return resolution;
    }

    private static void RevealInExplorer(string path)
    {
        MochiDock.Services.ShellLauncher.Reveal(path);
    }
}
