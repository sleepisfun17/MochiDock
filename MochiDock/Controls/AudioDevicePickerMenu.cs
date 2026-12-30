using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MochiDock.Core;
using MochiDock.ViewModels;

namespace MochiDock.Controls;

/// <summary>
/// Builds and opens the themed playback-device picker menu shared by Media, Controls, and the tray Control Center.
/// </summary>
public static class AudioDevicePickerMenu
{
    public static bool Show(
        FrameworkElement anchor,
        MainViewModel viewModel,
        PlacementMode placement = PlacementMode.Top,
        Action? onSelected = null,
        Action? onChooseSettings = null,
        Action? onClosed = null)
    {
        var devices = viewModel.GetAudioDevices();
        if (devices.Count == 0) return false;

        var menu = new ContextMenu
        {
            PlacementTarget = anchor,
            Placement = placement,
        };
        if (anchor.TryFindResource("ModernTrayMenuStyle") is Style menuStyle) menu.Style = menuStyle;
        var itemStyle = anchor.TryFindResource("ModernTrayMenuItemStyle") as Style;
        var sepStyle = anchor.TryFindResource("ModernTraySeparatorStyle") as Style;

        foreach (var device in devices)
        {
            var check = new TextBlock
            {
                Text = device.IsDefault ? "✓" : "",
                FontWeight = FontWeights.Bold,
                FontSize = 12,
            };
            check.SetResourceReference(TextBlock.ForegroundProperty, "IslandGreenBrush");

            var item = new MenuItem
            {
                Header = device.Name,
                Icon = check,
                IsCheckable = false,
            };
            if (itemStyle != null) item.Style = itemStyle;
            string id = device.Id;
            item.Click += (_, _) =>
            {
                viewModel.SelectAudioDevice(id);
                onSelected?.Invoke();
            };
            menu.Items.Add(item);
        }

        var sep = new Separator();
        if (sepStyle != null) sep.Style = sepStyle;
        menu.Items.Add(sep);

        var chooseItem = new MenuItem { Header = "Choose cycle devices…" };
        if (itemStyle != null) chooseItem.Style = itemStyle;
        chooseItem.Click += (_, _) =>
        {
            onChooseSettings?.Invoke();
            App.OpenSettings(SettingsSections.Music);
        };
        menu.Items.Add(chooseItem);

        if (onClosed != null)
            menu.Closed += (_, _) => onClosed();

        menu.IsOpen = true;
        return true;
    }
}
