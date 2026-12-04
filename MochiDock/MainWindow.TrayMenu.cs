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
                    MochiDock.Core.TaskbarBlockKind.System => ("Open Performance", "NavGauge", "Hide CPU and GPU"),
                    MochiDock.Core.TaskbarBlockKind.MemoryDisk => ("Open Performance", "NavGauge", "Hide memory and disk"),
                    MochiDock.Core.TaskbarBlockKind.Network => ("Open Performance", "NavGauge", "Hide network"),
                    MochiDock.Core.TaskbarBlockKind.Prayer => ("Open Prayer", "NavMoon", "Hide prayer"),
                    MochiDock.Core.TaskbarBlockKind.Weather => ("Open Weather", "NavWeather", "Hide weather"),
                    MochiDock.Core.TaskbarBlockKind.Batteries => ("Open Battery", "NavGauge", "Hide device batteries"),
                    _ => ("Open Performance", "NavGauge", "Hide block"),
                };
                menu.Items.Add(Item(openLabel, openIcon, () => _viewModel.OpenTaskbarBlock(k)));
                if (k == MochiDock.Core.TaskbarBlockKind.Batteries)
                    menu.Items.Add(Item("Refresh device batteries", null, () => _viewModel.Battery.RefreshDevices()));

                var targetZone = _viewModel.Taskbar.GetBlockZone(k) == MochiDock.Core.TaskbarZone.Left
                    ? MochiDock.Core.TaskbarZone.Right
                    : MochiDock.Core.TaskbarZone.Left;
                menu.Items.Add(Item(targetZone == MochiDock.Core.TaskbarZone.Left ? "Move to the left side" : "Move to the right side", "NavFx",
                    () => _viewModel.Taskbar.SetBlockZone(k, targetZone)));

                menu.Items.Add(new Separator { Style = sepStyle });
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
        menu.Items.Add(Item("Show dock", "dango.png", () => { _viewModel.PrepareHoverExpand(); _viewModel.IsExpanded = true; ActivateForKeyboard(); }));
        menu.Items.Add(Item("Music", "NavMusic", () => { _viewModel.ShowMedia(); ActivateForKeyboard(); }));
        menu.Items.Add(Item("Performance", "NavGauge", () => { _viewModel.ShowHardware(); ActivateForKeyboard(); }));
        bool waEnabled = settings.EnableWhatsApp;
        menu.Items.Add(Item(MochiDock.Core.OnboardingPolicy.WhatsAppTrayHeader(waEnabled), "NavMessage", () =>
        {
            if (MochiDock.Core.OnboardingPolicy.ShouldOpenWhatsAppSettings(waEnabled)) App.OpenSettings(MochiDock.Core.SettingsSections.WhatsApp);
            else _viewModel.WhatsApp.OpenDashboard();
        }));
        Sep();

        // Dock
        // Pinning a closed dock opens it, so "Pin dock open" always ends with the dock open.
        menu.Items.Add(Check("Pin dock open", _viewModel.IsPinned, () =>
        {
            _viewModel.IsPinned = !_viewModel.IsPinned;
            if (!_viewModel.IsPinned || _viewModel.IsExpanded) return;
            _viewModel.PrepareHoverExpand();
            _viewModel.IsExpanded = true;
            ActivateForKeyboard();
        }));
        menu.Items.Add(Check("Pin stats to capsule", _viewModel.IsStatsPinnedToCapsule, () => _viewModel.IsStatsPinnedToCapsule = !_viewModel.IsStatsPinnedToCapsule));
        menu.Items.Add(Check("Desktop companion", settings.EnableDesktopCompanion, () => _viewModel.UpdateSettings(x => x.EnableDesktopCompanion = !x.EnableDesktopCompanion, MochiDock.ViewModels.SettingsApply.Companion)));
        var visibility = Sub("Dock visibility", "NavPin");
        var currentVis = MochiDock.Core.DockVisibilityPolicy.Parse(settings.DockVisibilityMode);
        visibility.Items.Add(Check("Always visible", currentVis == MochiDock.Core.DockVisibilityMode.Always, () => _viewModel.ApplyDockVisibilityMode("Always")));
        visibility.Items.Add(Check("Auto-hide", currentVis == MochiDock.Core.DockVisibilityMode.AutoHide, () => _viewModel.ApplyDockVisibilityMode("AutoHide")));
        visibility.Items.Add(Check("Auto-hide when maximised", currentVis == MochiDock.Core.DockVisibilityMode.AutoHideMaximized, () => _viewModel.ApplyDockVisibilityMode("AutoHideMaximized")));
        visibility.Items.Add(Check("Mascot only", currentVis == MochiDock.Core.DockVisibilityMode.MascotOnly, () => _viewModel.ApplyDockVisibilityMode("MascotOnly")));
        visibility.Items.Add(Check("Minimal dot", currentVis == MochiDock.Core.DockVisibilityMode.MinimalDot, () => _viewModel.ApplyDockVisibilityMode("MinimalDot")));
        menu.Items.Add(visibility);
        // Back to the top centre of the dock monitor, brought to the front and opened.
        menu.Items.Add(Item("Reset dock position", null, () =>
        {
            _viewModel.UpdateSettings(x => x.IslandHorizontalRatio = null);
            PositionWindow();
            EnsureWindowTopmost();
            _viewModel.PrepareHoverExpand();
            _viewModel.IsExpanded = true;
            ActivateForKeyboard();
        }));
        Sep();

        // Notifications
        menu.Items.Add(CreateSnoozeMenu(itemStyle));
        menu.Items.Add(Check("Notification sounds", _viewModel.EnableSounds, () => _viewModel.EnableSounds = !_viewModel.EnableSounds));
        menu.Items.Add(Check("Do not disturb while gaming", settings.EnableGamingDnd, () => _viewModel.UpdateSettings(x => x.EnableGamingDnd = !x.EnableGamingDnd, MochiDock.ViewModels.SettingsApply.CapsuleRefresh)));
        Sep();

        // Privacy. A shortcut is named only while it is on, so the menu never promises a key that does nothing.
        string privacyKey = settings.EnablePrivacyScreenHotkey && MochiDock.Core.HotkeyParser.TryParse(settings.PrivacyScreenHotkey, out var pk, out _) ? $" ({pk.Text})" : "";
        menu.Items.Add(Item("Privacy screen" + privacyKey, "NavMonitor", () => _privacyScreen.Activate(_viewModel)));
        menu.Items.Add(Check("Exclude from screen capture", _viewModel.ExcludeFromScreenCapture, () => _viewModel.ExcludeFromScreenCapture = !_viewModel.ExcludeFromScreenCapture));
        menu.Items.Add(Check("Hide in full-screen apps", _viewModel.HideInFullscreen, () => _viewModel.HideInFullscreen = !_viewModel.HideInFullscreen));
        Sep();

        // Display: which monitor the dock is on, and that monitor's resolution.
        var monitorMenu = Sub("Monitor", "NavMonitor");
        foreach (var m in MultiMonitorHelper.GetAllMonitors())
        {
            bool isCurrent = m.DeviceName.Equals(settings.TargetMonitor, StringComparison.OrdinalIgnoreCase) ||
                             (string.IsNullOrEmpty(settings.TargetMonitor) && m.IsPrimary);
            monitorMenu.Items.Add(Check(m.DisplayLabel, isCurrent, () => SwitchMonitor(m)));
        }
        menu.Items.Add(monitorMenu);
        menu.Items.Add(CreateResolutionMenu(itemStyle, sepStyle));
        Sep();

        // Settings
        menu.Items.Add(Item("Settings…", "NavGear", () => App.OpenSettings()));
        menu.Items.Add(Item("Taskbar settings…", "NavGear", () => App.OpenSettings(MochiDock.Core.SettingsSections.Taskbar)));
        // Registering or removing the logon task takes a moment, so the item is disabled meanwhile.
        var startupItem = Check("Start with Windows", settings.StartWithWindows, () => { });
        startupItem.Click += async (s, e) =>
        {
            startupItem.IsEnabled = false;
            try { _viewModel.RecordStartWithWindows(await StartupService.ToggleAsync()); }
            catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "MochiDock startup"); }
            finally { startupItem.IsEnabled = true; }
        };
        _trayStartupItem = startupItem;
        menu.Items.Add(startupItem);
        var files = Sub("Files", "NavTray");
        files.Items.Add(Item("Reload settings", null, async () =>
        {
            try { await _viewModel.ReloadSettingsAsync(); PositionWindow(); }
            catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "MochiDock settings"); }
        }));
        files.Items.Add(Item("Show settings file", null, () => RevealInExplorer(SettingsService.SettingsFilePath)));
        files.Items.Add(Item("Open data folder", null, () => RevealInExplorer(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MochiDock"))));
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
