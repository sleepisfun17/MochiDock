using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views;

namespace MochiDock;

/// <summary>
/// Hosts the separate Control Center system tray icon, the tray-anchored <see cref="ControlCenterWindow"/> flyout,
/// and the optional global shortcut to toggle it from anywhere.
/// </summary>
public partial class MainWindow
{
    private const int HOTKEY_ID_CONTROL_CENTER = 9011;
    private Win32TrayIcon? _controlCenterTrayIcon;
    private ControlCenterWindow? _controlCenterWindow;
    private ContextMenu? _controlCenterTrayMenu;

    private void InitControlCenterTray()
    {
        IntPtr iconHandle = Win32TrayIcon.CreateControlCenterIconHandle();
        _controlCenterTrayIcon = new Win32TrayIcon(
            iconHandle,
            ownsIcon: iconHandle != IntPtr.Zero,
            tooltip: "MochiDock Control Center",
            iconId: 2,
            callbackMessage: Win32TrayIcon.ControlCenterCallbackMessage)
        {
            Visible = _viewModel.ShowControlCenterTrayIcon,
        };
        _controlCenterTrayIcon.LeftClick += () => ToggleControlCenterFlyout(anchorToTray: true);
        _controlCenterTrayIcon.RightClick += ShowControlCenterTrayMenu;
    }

    private void AttachControlCenterTray(IntPtr hwnd)
    {
        _controlCenterTrayIcon?.Attach(hwnd);
        SyncControlCenterTray();
    }

    private void SyncControlCenterTray()
    {
        if (_windowClosed || _controlCenterTrayIcon == null) return;
        bool show = _viewModel.ShowControlCenterTrayIcon;
        _controlCenterTrayIcon.Visible = show;
        if (!show) _controlCenterWindow?.HideFlyout();
    }

    private void ApplyControlCenterHotkey() => ApplyHotkey(
        HOTKEY_ID_CONTROL_CENTER,
        _viewModel.Settings.EnableControlCenterHotkey,
        _viewModel.Settings.ControlCenterHotkey,
        AppVolumePolicy.DefaultControlCenterHotkey,
        problem => _viewModel.ControlCenterHotkeyProblem = problem);

    private void ToggleControlCenterFlyout(bool anchorToTray)
    {
        if (_windowClosed || _privacyScreen.IsActive) return;
        try
        {
            if (_controlCenterWindow == null)
            {
                _controlCenterWindow = new ControlCenterWindow(_viewModel);
                _controlCenterWindow.OpenInDockRequested += () =>
                {
                    _viewModel.ShowQuickControls();
                    ActivateForKeyboard();
                };
            }

            (int X, int Y)? anchor = null;
            if (anchorToTray && _controlCenterTrayIcon != null && _controlCenterTrayIcon.TryGetAnchorPoint(out int ax, out int ay))
                anchor = (ax, ay);

            _controlCenterWindow.Toggle(anchor);
        }
        catch (Exception ex)
        {
            AppLog.Warn("ControlCenter", ex);
        }
    }

    private void ShowControlCenterTrayMenu()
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

            menu.Items.Add(Item("Open Control Center", "NavSliders", () => ToggleControlCenterFlyout(anchorToTray: true)));
            menu.Items.Add(Item("Open Controls in dock", "NavMonitor", () => { _viewModel.ShowQuickControls(); ActivateForKeyboard(); }));
            menu.Items.Add(new Separator { Style = sepStyle });
            menu.Items.Add(Item("Rotate audio output", "NavSpeaker", () => _viewModel.SwitchNextAudioDevice()));
            menu.Items.Add(Item(_viewModel.AudioService.IsMuted() ? "Unmute speakers" : "Mute speakers", "NavSpeaker", () => _viewModel.AudioService.ToggleMute()));
            menu.Items.Add(new Separator { Style = sepStyle });
            menu.Items.Add(Item("Control Center settings…", "NavGear", () => App.OpenSettings(SettingsSections.Tabs)));
            menu.Items.Add(Item("Hide Control Center tray icon", null, () => _viewModel.ShowControlCenterTrayIcon = false));

            _controlCenterTrayMenu = menu;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.PlacementTarget = this;
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            menu.IsOpen = true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("ControlCenter", ex);
        }
    }

    private void DisposeControlCenter()
    {
        if (_controlCenterWindow != null)
        {
            try { _controlCenterWindow.CloseForExit(); }
            catch (Exception ex) { AppLog.Warn("ControlCenter", ex); }
            _controlCenterWindow = null;
        }
        if (_controlCenterTrayIcon != null)
        {
            _controlCenterTrayIcon.Visible = false;
            _controlCenterTrayIcon.Dispose();
            _controlCenterTrayIcon = null;
        }
    }
}
