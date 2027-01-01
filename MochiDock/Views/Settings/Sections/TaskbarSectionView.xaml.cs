using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using Binding = System.Windows.Data.Binding;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// Advanced Settings > Taskbar: live preview bar, per-item readout checkboxes, Left/Right zone toggle, block ordering,
/// multi-monitor display picker, offsets, font, spacing, stable width, network unit/arrows, refresh rate, and adaptive colours.
/// </summary>
public partial class TaskbarSectionView : SettingsSectionBase
{
    private static readonly double[] FontSizeChoices = { 0, 9, 10, 11, 12, 13, 14, 16, 18, 20, 22, 24 };
    private static readonly int[] BlockSpacingChoices = { 0, 6, 8, 10, 12, 16, 20, 24, 32 };
    private static readonly int[] RefreshChoices = { 1, 2, 3 };

    private static readonly TaskbarSnapshot PreviewFallback = new()
    {
        CpuPercent = 14,
        CpuTempC = 48,
        CpuTempMeasured = false,
        GpuPercent = 22,
        GpuTempC = 41,
        RamPercent = 46,
        DiskPercent = 3,
        NetUpBytesPerSecond = 128 * 1024,
        NetDownBytesPerSecond = 2.4 * 1024 * 1024,
        PrayerName = "Asr",
        PrayerTime = "15:20",
        PrayerRemaining = TimeSpan.FromMinutes(85),
        WeatherTempC = 18,
        WindMetersPerSecond = 6,
        WindGustMetersPerSecond = 10,
        WindFrom = 285,
        WeatherGlyph = "⛅",
        WeatherCondition = "Cloudy",
        Batteries = new[]
        {
            new TaskbarBattery("\uE962", "Mouse", "2.4G", 78, false, false, DateTimeOffset.UtcNow),
            new TaskbarBattery("\uE765", "Keyboard", "Bluetooth", 64, true, false, DateTimeOffset.UtcNow),
        },
    };

    private readonly ReorderableCardList<TaskbarBlockKind> _reorder;
    private static readonly int[] PrayerApproachChoices = { 0, 5, 10, 15, 20, 30, 60 };
    private static readonly int[] PrayerElapsedChoices = { 0, 10, 15, 20, 30, 45, 60 };
    private static readonly int[] PrayerAlternateChoices = { 0, 5, 10, 15, 30, 60 };
    private bool _listsPopulated;
    private bool _previewDark = true;
    private MainViewModel? _previewVm;

    public TaskbarSectionView()
    {
        InitializeComponent();
        _reorder = new(this, BlockOrderList, "MochiDock.TaskbarBlockKind", (kind, index) =>
        {
            if (ViewModel is not { } vm) return;
            vm.Taskbar.MoveBlockTo(kind, index);
            BuildBlockOrderList(vm);
        });
        Loaded += (_, _) => HookPreviewEvents();
        Unloaded += (_, _) => UnhookPreviewEvents();
    }

    private void HookPreviewEvents()
    {
        var vm = ViewModel;
        if (ReferenceEquals(_previewVm, vm)) return;
        UnhookPreviewEvents();
        _previewVm = vm;
        if (_previewVm != null)
        {
            _previewVm.Taskbar.BlocksChanged += OnLiveTaskbarChanged;
            _previewVm.Taskbar.StyleChanged += OnLiveTaskbarChanged;
        }
    }

    private void UnhookPreviewEvents()
    {
        if (_previewVm != null)
        {
            _previewVm.Taskbar.BlocksChanged -= OnLiveTaskbarChanged;
            _previewVm.Taskbar.StyleChanged -= OnLiveTaskbarChanged;
            _previewVm = null;
        }
    }

    private void OnLiveTaskbarChanged() => Dispatcher.BeginInvoke(UpdatePreview);

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;

        HookPreviewEvents();
        EnsureComboLists();
        PopulateMonitorCombo(vm.Taskbar.Monitor);
        BuildBlockOrderList(vm);

        PlaceTrayRadio.IsChecked = vm.Taskbar.CurrentPlacement == TaskbarPlacementMode.LeftOfTray;
        PlaceTaskButtonsRadio.IsChecked = vm.Taskbar.CurrentPlacement == TaskbarPlacementMode.AfterTaskButtons;

        LeftOffsetStepper.SyncIfNotFocused(vm.Taskbar.LeftOffsetPx);
        RightOffsetStepper.SyncIfNotFocused(vm.Taskbar.OffsetPx);
        VerticalOffsetStepper.SyncIfNotFocused(vm.Taskbar.VerticalOffsetPx);

        SelectFontFamily(vm.Taskbar.FontFamily);
        SelectFontSize(vm.Taskbar.FontSize);
        SelectBlockSpacing(vm.Taskbar.BlockSpacing);
        SelectBatteryLayout(vm.Taskbar.BatteryLayout);
        SelectRefreshSeconds(vm.Taskbar.RefreshSeconds);

        BoldCheck.IsChecked = vm.Taskbar.FontBold;
        StableWidthCheck.IsChecked = vm.Taskbar.StableWidth;
        CompactLabelsCheck.IsChecked = vm.Taskbar.CompactLabels;
        Select(PrayerDisplayCombo, vm.Taskbar.PrayerDisplay);
        SelectInt(PrayerAlternateCombo, TaskbarStyle.ClampPrayerAlternateSeconds(vm.Taskbar.PrayerAlternateSeconds), "seconds");
        SelectInt(PrayerApproachCombo, TaskbarStyle.ClampPrayerWindowMinutes(vm.Taskbar.PrayerApproachMinutes), "min");
        SelectInt(PrayerElapsedCombo, TaskbarStyle.ClampPrayerWindowMinutes(vm.Taskbar.PrayerElapsedMinutes), "min");
        Select(PrayerAlertStyleCombo, vm.Taskbar.PrayerAlertStyle);

        var arrows = TaskbarStyle.ParseArrowStyle(vm.Taskbar.NetworkArrows);
        ArrowClassicRadio.IsChecked = arrows == TaskbarArrowStyle.Arrow;
        ArrowTriangleRadio.IsChecked = arrows == TaskbarArrowStyle.Triangle;
        ArrowEmojiRadio.IsChecked = arrows == TaskbarArrowStyle.Emoji;

        var weatherIcon = TaskbarStyle.ParseWeatherIconStyle(vm.Taskbar.WeatherIcon);
        WeatherIconEmojiRadio.IsChecked = weatherIcon == TaskbarWeatherIconStyle.Emoji;
        WeatherIconMonoRadio.IsChecked = weatherIcon == TaskbarWeatherIconStyle.Monochrome;

        if (!LabelColorBox.IsKeyboardFocusWithin)
        {
            LabelColorBox.Text = vm.Taskbar.LabelColor;
            LabelColorRow.Validation = "";
        }
        UpdateColorSwatch(LabelColorSwatch, vm.Taskbar.LabelColor);

        if (!ValueColorBox.IsKeyboardFocusWithin)
        {
            ValueColorBox.Text = vm.Taskbar.ValueColor;
            ValueColorRow.Validation = "";
        }
        UpdateColorSwatch(ValueColorSwatch, vm.Taskbar.ValueColor);

        UpdatePreview();
    }

    private static void AddComboItems(ComboBox combo, params (string Label, object Tag)[] entries)
    {
        foreach (var (label, tag) in entries)
            combo.Items.Add(new ComboBoxItem { Content = label, Tag = tag });
    }

    private static bool TrySelectByStringTag(ComboBox combo, string target)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag as string ?? "", target, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return true;
            }
        }
        return false;
    }

    private void EnsureComboLists()
    {
        if (_listsPopulated) return;
        _listsPopulated = true;

        PrayerDisplayCombo.Items.Add(new ComboBoxItem { Content = "Time & remaining (Asr 15:20 / in 1h 25m)", Tag = "TimeAndRemaining" });
        PrayerDisplayCombo.Items.Add(new ComboBoxItem { Content = "Remaining only (Asr / in 1h 25m)", Tag = "Remaining" });
        PrayerDisplayCombo.Items.Add(new ComboBoxItem { Content = "Time only (Asr / 15:20)", Tag = "Time" });

        foreach (int sec in PrayerAlternateChoices)
            PrayerAlternateCombo.Items.Add(new ComboBoxItem { Content = sec <= 0 ? "Off" : $"{sec} seconds", Tag = sec });
        foreach (int min in PrayerApproachChoices)
            PrayerApproachCombo.Items.Add(new ComboBoxItem { Content = min <= 0 ? "Off" : $"{min} min", Tag = min });
        foreach (int min in PrayerElapsedChoices)
            PrayerElapsedCombo.Items.Add(new ComboBoxItem { Content = min <= 0 ? "Off" : $"{min} min", Tag = min });

        PrayerAlertStyleCombo.Items.Add(new ComboBoxItem { Content = "Tinted pill", Tag = "Pill" });
        PrayerAlertStyleCombo.Items.Add(new ComboBoxItem { Content = "Tinted pill (pulsing)", Tag = "PillPulse" });
        PrayerAlertStyleCombo.Items.Add(new ComboBoxItem { Content = "Text only", Tag = "TextOnly" });


        AddComboItems(FontFamilyCombo,
            ("Windows default (Segoe UI)", ""),
            ("Quicksand (MochiDock)", "Quicksand"));

        var systemNames = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Where(n => !string.IsNullOrWhiteSpace(n) && !string.Equals(n, "Quicksand", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase);
        foreach (var name in systemNames)
            FontFamilyCombo.Items.Add(new ComboBoxItem { Content = name, Tag = name });

        foreach (double size in FontSizeChoices)
            FontSizeCombo.Items.Add(new ComboBoxItem { Content = size <= 0 ? "Auto (fit taskbar)" : $"{size:0} px", Tag = size });

        foreach (int spacing in BlockSpacingChoices)
            BlockSpacingCombo.Items.Add(new ComboBoxItem { Content = spacing <= 0 ? "Auto (with font)" : $"{spacing} px", Tag = spacing });

        foreach (int sec in RefreshChoices)
            RefreshCombo.Items.Add(new ComboBoxItem { Content = sec == 1 ? "1 second" : $"{sec} seconds", Tag = sec });

        AddComboItems(BatteryLayoutCombo,
            ("Auto (1 big, 2+ stacked)", "Auto"),
            ("Side by side (classic)", "Horizontal"),
            ("Always stacked (2-line)", "Stacked"));
    }

    private void PrayerDisplay_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PrayerDisplayCombo.SelectedItem is ComboBoxItem { Tag: string display })
            ViewModel.Taskbar.PrayerDisplay = display;
    }

    private void PrayerAlternate_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PrayerAlternateCombo.SelectedItem is ComboBoxItem { Tag: int sec })
            ViewModel.Taskbar.PrayerAlternateSeconds = sec;
    }

    private void PrayerApproach_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PrayerApproachCombo.SelectedItem is ComboBoxItem { Tag: int min })
            ViewModel.Taskbar.PrayerApproachMinutes = min;
    }

    private void PrayerElapsed_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PrayerElapsedCombo.SelectedItem is ComboBoxItem { Tag: int min })
            ViewModel.Taskbar.PrayerElapsedMinutes = min;
    }

    private void PrayerAlertStyle_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PrayerAlertStyleCombo.SelectedItem is ComboBoxItem { Tag: string style })
            ViewModel.Taskbar.PrayerAlertStyle = style;
    }

    private static void SelectInt(ComboBox combo, int value, string unit)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (item.Tag is int v && v == value)
            {
                combo.SelectedItem = item;
                return;
            }
        }
        var custom = new ComboBoxItem { Content = $"{value} {unit}", Tag = value };
        combo.Items.Add(custom);
        combo.SelectedItem = custom;
    }

    private static void Select(ComboBox combo, string tag)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        combo.SelectedIndex = 0;
    }

    private void PopulateMonitorCombo(string currentMonitor)
    {
        MonitorCombo.Items.Clear();
        AddComboItems(MonitorCombo,
            ("Primary display", TaskbarMonitorSelection.Primary),
            ("Same as MochiDock", TaskbarMonitorSelection.FollowDock),
            ("All displays", TaskbarMonitorSelection.All));

        var monitors = MultiMonitorHelper.GetAllMonitors();
        foreach (var m in monitors)
            MonitorCombo.Items.Add(new ComboBoxItem { Content = m.DisplayLabel, Tag = m.DeviceName });

        string target = currentMonitor?.Trim() ?? "";
        if (TrySelectByStringTag(MonitorCombo, target)) return;
        var disconnected = new ComboBoxItem { Content = $"{target} (disconnected)", Tag = target };
        MonitorCombo.Items.Add(disconnected);
        MonitorCombo.SelectedItem = disconnected;
        RebuildPerMonitorModes();
    }

    private void SelectFontFamily(string family)
    {
        string target = family?.Trim() ?? "";
        if (TrySelectByStringTag(FontFamilyCombo, target)) return;
        var custom = new ComboBoxItem { Content = target, Tag = target };
        FontFamilyCombo.Items.Add(custom);
        FontFamilyCombo.SelectedItem = custom;
    }

    private void SelectFontSize(double size)
    {
        double clamped = TaskbarStyle.ClampFontSize(size);
        foreach (ComboBoxItem item in FontSizeCombo.Items)
        {
            if (item.Tag is double d && Math.Abs(d - clamped) < 0.05)
            {
                FontSizeCombo.SelectedItem = item;
                return;
            }
        }
        var custom = new ComboBoxItem { Content = $"{clamped:0.#} px", Tag = clamped };
        FontSizeCombo.Items.Add(custom);
        FontSizeCombo.SelectedItem = custom;
    }

    private void SelectBlockSpacing(int spacing)
    {
        int clamped = TaskbarStyle.ClampBlockSpacing(spacing);
        foreach (ComboBoxItem item in BlockSpacingCombo.Items)
        {
            if (item.Tag is int s && s == clamped)
            {
                BlockSpacingCombo.SelectedItem = item;
                return;
            }
        }
        var custom = new ComboBoxItem { Content = $"{clamped} px", Tag = clamped };
        BlockSpacingCombo.Items.Add(custom);
        BlockSpacingCombo.SelectedItem = custom;
    }

    private void SelectRefreshSeconds(int sec)
    {
        int clamped = TaskbarStyle.ClampRefreshSeconds(sec);
        foreach (ComboBoxItem item in RefreshCombo.Items)
        {
            if (item.Tag is int s && s == clamped)
            {
                RefreshCombo.SelectedItem = item;
                return;
            }
        }
    }

    private void SelectBatteryLayout(string layout)
    {
        string target = TaskbarStyle.FormatBatteryLayout(TaskbarStyle.ParseBatteryLayout(layout));
        foreach (ComboBoxItem item in BatteryLayoutCombo.Items)
        {
            if (string.Equals(item.Tag as string, target, StringComparison.OrdinalIgnoreCase))
            {
                BatteryLayoutCombo.SelectedItem = item;
                return;
            }
        }
    }

    // ---- Live preview ----------------------------------------------------------------------------------------------------------------------

    private void PreviewTheme_Click(object sender, RoutedEventArgs e)
    {
        _previewDark = ReferenceEquals(sender, PreviewDarkBtn);
        PreviewDarkBtn.Tag = _previewDark ? "Selected" : null;
        PreviewLightBtn.Tag = _previewDark ? null : "Selected";
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var vm = ViewModel;
        if (vm == null) return;

        PreviewBar.Background = new SolidColorBrush(_previewDark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF3, 0xF3, 0xF3));
        PreviewEmptyHint.Foreground = new SolidColorBrush(_previewDark ? Color.FromRgb(0xB8, 0xB8, 0xB8) : Color.FromRgb(0x55, 0x55, 0x55));

        var (left, right) = vm.Taskbar.BuildPreview(PreviewFallback);
        var dpiInfo = VisualTreeHelper.GetDpi(this);
        double dpi = dpiInfo.PixelsPerInchX > 0 ? dpiInfo.PixelsPerInchX : 96.0;
        double scale = dpiInfo.DpiScaleY > 0 ? dpiInfo.DpiScaleY : 1.0;
        int heightPx = Math.Max(24, (int)Math.Round(48 * scale));
        var style = vm.Taskbar.CurrentAppearance;
        bool bg = vm.Battery.ShowTaskbarBackground;

        PreviewLeftImage.Source = RenderPreviewBitmap(left, dpi, _previewDark, heightPx, bg, style);
        PreviewRightImage.Source = RenderPreviewBitmap(right, dpi, _previewDark, heightPx, bg, style);
        PreviewEmptyHint.Visibility = left.Count == 0 && right.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static BitmapSource? RenderPreviewBitmap(
        IReadOnlyList<TaskbarBlock> blocks,
        double dpi,
        bool darkTaskbar,
        int heightPx,
        bool background,
        TaskbarAppearance style)
    {
        var render = TaskbarReadoutRenderer.Render(blocks, dpi, darkTaskbar, heightPx, background, style);
        if (render == null) return null;
        var bmp = BitmapSource.Create(render.Width, render.Height, dpi, dpi, PixelFormats.Pbgra32, null, render.Pixels, render.Width * 4);
        bmp.Freeze();
        return bmp;
    }

    // ---- Blocks, side & order --------------------------------------------------------------------------------------------------------------

    private void BuildBlockOrderList(MainViewModel vm)
    {
        _reorder.CaptureLayout();
        BlockOrderList.Children.Clear();
        var order = vm.Taskbar.BlockOrder;
        for (int i = 0; i < order.Count; i++)
        {
            var kind = order[i];
            BlockOrderList.Children.Add(BuildBlockCard(vm, kind, i == 0, i == order.Count - 1));
        }
        _reorder.AnimateFromCaptured();
    }

    private Border BuildBlockCard(MainViewModel vm, TaskbarBlockKind kind, bool isFirst, bool isLast)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 0, 6),
        };
        card.SetResourceReference(Border.BackgroundProperty, "IslandSubCardBackgroundBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "IslandSubCardBorderBrush");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var grip = new TextBlock
        {
            Text = "⋮⋮",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            Cursor = System.Windows.Input.Cursors.SizeAll,
            ToolTip = "Drag to reorder",
        };
        grip.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
        grid.Children.Add(grip);

        var left = new StackPanel();
        var title = new TextBlock { Text = BlockTitle(kind), FontSize = 13 };
        title.Style = (Style)FindResource("CardBodyText");
        left.Children.Add(title);

        var items = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var s = vm.Settings;
        switch (kind)
        {
            case TaskbarBlockKind.System:
                items.Children.Add(ItemCheck("CPU load", vm.Taskbar, nameof(vm.Taskbar.ShowCpuLoad), "Show CPU load on the taskbar"));
                items.Children.Add(ItemCheck("CPU temp", vm.Taskbar, nameof(vm.Taskbar.ShowCpuTemp), "Show CPU temperature on the taskbar (~ indicates estimate)"));
                items.Children.Add(ItemCheck("GPU load", vm.Taskbar, nameof(vm.Taskbar.ShowGpuLoad), "Show GPU load on the taskbar"));
                items.Children.Add(ItemCheck("GPU temp", vm.Taskbar, nameof(vm.Taskbar.ShowGpuTemp), "Show GPU temperature on the taskbar"));
                break;
            case TaskbarBlockKind.MemoryDisk:
                items.Children.Add(ItemCheck("Memory", vm.Taskbar, nameof(vm.Taskbar.ShowMemory), "Show memory usage on the taskbar"));
                items.Children.Add(ItemCheck("Disk", vm.Taskbar, nameof(vm.Taskbar.ShowDisk), "Show disk activity on the taskbar"));
                break;
            case TaskbarBlockKind.Network:
                items.Children.Add(ItemCheck("Upload", vm.Taskbar, nameof(vm.Taskbar.ShowUpload), "Show network upload rate on the taskbar"));
                items.Children.Add(ItemCheck("Download", vm.Taskbar, nameof(vm.Taskbar.ShowDownload), "Show network download rate on the taskbar"));
                break;
            case TaskbarBlockKind.Prayer:
                items.Children.Add(ItemCheck("Next prayer", vm.Taskbar, nameof(vm.Taskbar.ShowPrayer), "Show the next prayer on the taskbar", s.EnablePrayerTimes));
                if (!s.EnablePrayerTimes) left.Children.Add(NoteText("Turn on prayer times in Weather & Prayer first."));
                break;
            case TaskbarBlockKind.Weather:
                items.Children.Add(ItemCheck("Temperature", vm.Taskbar, nameof(vm.Taskbar.ShowWeatherTemp), "Show weather temperature on the taskbar", s.ShowWeatherTab));
                items.Children.Add(ItemCheck("Wind", vm.Taskbar, nameof(vm.Taskbar.ShowWeatherWind), "Show wind speed on the taskbar", s.ShowWeatherTab));
                var gusts = ItemCheck("Gusts", vm.Taskbar, nameof(vm.Taskbar.ShowWeatherGusts), "Show wind gusts behind the wind speed on the taskbar", s.ShowWeatherTab);
                gusts.ToolTip = "Shown behind the wind speed, as in 8/13 m/s, while Wind is on";
                items.Children.Add(gusts);
                if (!s.ShowWeatherTab) left.Children.Add(NoteText("Turn on the Weather tab in Tabs & Modules first."));
                break;
            case TaskbarBlockKind.Batteries:
                items.Children.Add(ItemCheck("Device batteries", vm.Battery, nameof(vm.Battery.ShowDevicesOnTaskbar), "Show wireless device batteries on the taskbar", s.EnableDeviceBatteries));
                if (!s.EnableDeviceBatteries) left.Children.Add(NoteText("Turn on wireless device batteries in Hardware & Power first."));
                break;
            case TaskbarBlockKind.AiUsage:
                items.Children.Add(ItemCheck("AI usage", vm.Taskbar, nameof(vm.Taskbar.ShowAiUsage), "Show AI usage limits on the taskbar", s.ShowAiUsageTab));
                items.Children.Add(ItemCheck("Monochrome icons", vm.Taskbar, nameof(vm.Taskbar.AiMonoIcons), "Draw AI provider icons in a single monochrome color matching the taskbar text", s.ShowAiUsageTab));
                if (!s.ShowAiUsageTab) left.Children.Add(NoteText("Turn on the AI usage tab in Tabs & Modules first."));
                break;
        }
        left.Children.Add(items);
        Grid.SetColumn(left, 1);
        grid.Children.Add(left);

        var zone = vm.Taskbar.GetBlockZone(kind);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };

        var leftBtn = new Button
        {
            Style = (Style)FindResource("MonitorSelectionButton"),
            Content = "Left",
            FontSize = 11,
            Padding = new Thickness(8, 3, 8, 3),
            Tag = zone == TaskbarZone.Left ? "Selected" : null,
            ToolTip = "Place this block on the left edge of the taskbar",
        };
        System.Windows.Automation.AutomationProperties.SetName(leftBtn, $"Place {BlockTitle(kind)} on left side");
        leftBtn.Click += (_, _) => { ViewModel?.Taskbar.SetBlockZone(kind, TaskbarZone.Left); if (ViewModel != null) BuildBlockOrderList(ViewModel); };

        var rightBtn = new Button
        {
            Style = (Style)FindResource("MonitorSelectionButton"),
            Content = "Right",
            FontSize = 11,
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(6, 0, 0, 0),
            Tag = zone == TaskbarZone.Right ? "Selected" : null,
            ToolTip = "Place this block on the right side of the taskbar",
        };
        System.Windows.Automation.AutomationProperties.SetName(rightBtn, $"Place {BlockTitle(kind)} on right side");
        rightBtn.Click += (_, _) => { ViewModel?.Taskbar.SetBlockZone(kind, TaskbarZone.Right); if (ViewModel != null) BuildBlockOrderList(ViewModel); };

        var up = new Button
        {
            Style = (Style)FindResource("ActionButton"),
            Content = "▲",
            Width = 28,
            Padding = new Thickness(0, 3, 0, 3),
            Margin = new Thickness(10, 0, 0, 0),
            IsEnabled = !isFirst,
            ToolTip = "Move block up",
        };
        System.Windows.Automation.AutomationProperties.SetName(up, $"Move {BlockTitle(kind)} up");
        up.Click += (_, _) => { ViewModel?.Taskbar.MoveBlock(kind, -1); if (ViewModel != null) BuildBlockOrderList(ViewModel); };

        var down = new Button
        {
            Style = (Style)FindResource("ActionButton"),
            Content = "▼",
            Width = 28,
            Padding = new Thickness(0, 3, 0, 3),
            Margin = new Thickness(8, 0, 0, 0),
            IsEnabled = !isLast,
            ToolTip = "Move block down",
        };
        System.Windows.Automation.AutomationProperties.SetName(down, $"Move {BlockTitle(kind)} down");
        down.Click += (_, _) => { ViewModel?.Taskbar.MoveBlock(kind, +1); if (ViewModel != null) BuildBlockOrderList(ViewModel); };

        controls.Children.Add(leftBtn);
        controls.Children.Add(rightBtn);
        controls.Children.Add(up);
        controls.Children.Add(down);
        Grid.SetColumn(controls, 2);
        grid.Children.Add(controls);

        card.Child = grid;
        _reorder.Attach(card, kind);
        return card;
    }

    // The source is explicit: the section's DataContext is MainViewModel, and these settings live on its feature view models.
    private CheckBox ItemCheck(string label, object source, string propertyName, string automationName, bool enabled = true)
    {
        var box = new CheckBox
        {
            Style = (Style)FindResource("ModernDarkCheckBox"),
            Content = label,
            IsEnabled = enabled,
            Margin = new Thickness(0, 4, 14, 0),
        };
        System.Windows.Automation.AutomationProperties.SetName(box, automationName);
        box.SetBinding(CheckBox.IsCheckedProperty, new Binding(propertyName) { Source = source, Mode = BindingMode.TwoWay });
        return box;
    }

    private TextBlock NoteText(string message)
    {
        var tb = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        tb.Style = (Style)FindResource("CardCaptionText");
        return tb;
    }

    private static string BlockTitle(TaskbarBlockKind kind) => kind switch
    {
        TaskbarBlockKind.System => "CPU & GPU",
        TaskbarBlockKind.MemoryDisk => "Memory & Disk",
        TaskbarBlockKind.Network => "Network",
        TaskbarBlockKind.Prayer => "Next prayer",
        TaskbarBlockKind.Weather => "Weather",
        TaskbarBlockKind.Batteries => "Device batteries",
        TaskbarBlockKind.AiUsage => "AI usage",
        _ => kind.ToString(),
    };

    // ---- Display & placement ---------------------------------------------------------------------------------------------------------------

    private void Monitor_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        if (MonitorCombo.SelectedItem is ComboBoxItem item)
            ViewModel.Taskbar.Monitor = item.Tag as string ?? "";
        RebuildPerMonitorModes();
    }

    private void RebuildPerMonitorModes()
    {
        var vm = ViewModel;
        if (vm == null) return;
        bool isAll = string.Equals(vm.Settings.TaskbarMonitor, TaskbarMonitorSelection.All, StringComparison.OrdinalIgnoreCase);
        PerMonitorRow.Visibility = isAll ? Visibility.Visible : Visibility.Collapsed;
        if (!isAll) return;

        PerMonitorPanel.Children.Clear();
        foreach (var mon in MultiMonitorHelper.GetAllMonitors())
        {
            string hwId = MultiMonitorHelper.GetMonitorHardwareId(mon.DeviceName);
            string current = vm.Settings.TaskbarMonitorModes.TryGetValue(hwId, out var mode)
                ? TaskbarMonitorMode.Normalize(mode)
                : TaskbarMonitorMode.Auto;

            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBlock
            {
                Text = mon.DisplayLabel,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 8, 0)
            };
            label.SetResourceReference(TextBlock.StyleProperty, "CardCaptionText");

            var combo = new ComboBox { Width = 136 };
            combo.SetResourceReference(ComboBox.StyleProperty, "ModernDarkComboBox");
            combo.Items.Add(new ComboBoxItem { Content = "Auto (fit)", Tag = TaskbarMonitorMode.Auto });
            combo.Items.Add(new ComboBoxItem { Content = "Right side only", Tag = TaskbarMonitorMode.RightOnly });
            combo.Items.Add(new ComboBoxItem { Content = "Off", Tag = TaskbarMonitorMode.Off });
            combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == current) ?? combo.Items[0];
            combo.SelectionChanged += (_, _) =>
            {
                if (Loading || combo.SelectedItem is not ComboBoxItem sel) return;
                string next = sel.Tag as string ?? TaskbarMonitorMode.Auto;
                vm.UpdateSettings(x =>
                {
                    if (next == TaskbarMonitorMode.Auto) x.TaskbarMonitorModes.Remove(hwId);
                    else x.TaskbarMonitorModes[hwId] = next;
                }, SettingsApply.None);
            };

            Grid.SetColumn(combo, 1);
            row.Children.Add(label);
            row.Children.Add(combo);
            PerMonitorPanel.Children.Add(row);
        }
    }

    private void Placement_Checked(object sender, RoutedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        ViewModel.Taskbar.Placement = PlaceTaskButtonsRadio.IsChecked == true ? "AfterTaskButtons" : "LeftOfTray";
    }

    private void LeftOffset_Changed(int value) { if (!Loading && ViewModel != null) ViewModel.Taskbar.LeftOffsetPx = value; }
    private void LeftOffset_ValidationChanged(string msg) => LeftOffsetRow.Validation = msg;
    private void RightOffset_Changed(int value) { if (!Loading && ViewModel != null) ViewModel.Taskbar.OffsetPx = value; }
    private void RightOffset_ValidationChanged(string msg) => OffsetRow.Validation = msg;
    private void VerticalOffset_Changed(int value) { if (!Loading && ViewModel != null) ViewModel.Taskbar.VerticalOffsetPx = value; }
    private void VerticalOffset_ValidationChanged(string msg) => VerticalOffsetRow.Validation = msg;

    // ---- Appearance & formatting -----------------------------------------------------------------------------------------------------------

    private void FontFamily_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        if (FontFamilyCombo.SelectedItem is ComboBoxItem item)
            ViewModel.Taskbar.FontFamily = item.Tag as string ?? "";
    }

    private void FontSize_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        if (FontSizeCombo.SelectedItem is ComboBoxItem item && item.Tag is double d)
            ViewModel.Taskbar.FontSize = d;
    }

    private void BlockSpacing_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        if (BlockSpacingCombo.SelectedItem is ComboBoxItem item && item.Tag is int s)
            ViewModel.Taskbar.BlockSpacing = s;
    }

    private void Refresh_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        if (RefreshCombo.SelectedItem is ComboBoxItem item && item.Tag is int sec)
            ViewModel.Taskbar.RefreshSeconds = sec;
    }

    private void BatteryLayout_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        if (BatteryLayoutCombo.SelectedItem is ComboBoxItem item && item.Tag is string layout)
            ViewModel.Taskbar.BatteryLayout = layout;
    }

    private void Arrows_Checked(object sender, RoutedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        if (ArrowEmojiRadio.IsChecked == true) ViewModel.Taskbar.NetworkArrows = "Emoji";
        else if (ArrowTriangleRadio.IsChecked == true) ViewModel.Taskbar.NetworkArrows = "Triangle";
        else ViewModel.Taskbar.NetworkArrows = "Arrow";
    }

    private void WeatherIcon_Checked(object sender, RoutedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        ViewModel.Taskbar.WeatherIcon = WeatherIconMonoRadio.IsChecked == true ? "Monochrome" : "Emoji";
    }

    private void LabelColor_LostFocus(object sender, RoutedEventArgs e) =>
        CommitColor(LabelColorBox, LabelColorRow, LabelColorSwatch, ViewModel?.Taskbar.LabelColor ?? "", c => { if (ViewModel != null) ViewModel.Taskbar.LabelColor = c; });

    private void LabelColor_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { LabelColor_LostFocus(sender, e); e.Handled = true; }
    }

    private void LabelColorReset_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ViewModel.Taskbar.LabelColor = "";
        LabelColorBox.Text = "";
        LabelColorRow.Validation = "";
        UpdateColorSwatch(LabelColorSwatch, "");
    }

    private void ValueColor_LostFocus(object sender, RoutedEventArgs e) =>
        CommitColor(ValueColorBox, ValueColorRow, ValueColorSwatch, ViewModel?.Taskbar.ValueColor ?? "", c => { if (ViewModel != null) ViewModel.Taskbar.ValueColor = c; });

    private void ValueColor_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ValueColor_LostFocus(sender, e); e.Handled = true; }
    }

    private void ValueColorReset_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ViewModel.Taskbar.ValueColor = "";
        ValueColorBox.Text = "";
        ValueColorRow.Validation = "";
        UpdateColorSwatch(ValueColorSwatch, "");
    }

    private void CommitColor(TextBox box, SettingRow row, Border swatch, string current, Action<string> apply)
    {
        if (Loading || ViewModel == null) return;
        string raw = box.Text.Trim();
        if (raw.Length == 0)
        {
            apply("");
            row.Validation = "";
            UpdateColorSwatch(swatch, "");
            return;
        }
        string norm = TaskbarStyle.NormalizeHexColor(raw);
        if (norm.Length == 0)
        {
            row.Validation = "Enter a 6-digit hex color such as #80CBC4, or clear for Auto.";
            box.Text = current;
            UpdateColorSwatch(swatch, current);
            return;
        }
        apply(norm);
        box.Text = norm;
        row.Validation = "";
        UpdateColorSwatch(swatch, norm);
    }

    private static void UpdateColorSwatch(Border swatch, string hex)
    {
        if (TaskbarStyle.TryParseHexColor(hex, out byte r, out byte g, out byte b))
            swatch.Background = new SolidColorBrush(Color.FromRgb(r, g, b));
        else
            swatch.SetResourceReference(Border.BackgroundProperty, "IslandSecondaryInkBrush");
    }
}
