using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Theme, dock style, monitor and capsule layout. Writes go through <see cref="MainViewModel.UpdateSettings"/>.</summary>
public partial class AppearanceSectionView : SettingsSectionBase
{
    public AppearanceSectionView()
    {
        InitializeComponent();
        foreach (var preset in InterfaceScale.Presets)
            ScaleCombo.Items.Add(new ComboBoxItem { Content = preset == InterfaceScale.Default ? $"{preset}% (default)" : $"{preset}%", Tag = preset });
    }

    protected override void LoadFromSettings()
    {
        StartupCheck.IsChecked = ViewModel?.Settings.StartWithWindows ?? false;

        // Labels carry today's date as the example, so rebuild them each time the page is shown.
        var chosenDate = DateDisplay.Parse(ViewModel?.Settings.DateFormat);
        DateFormatCombo.Items.Clear();
        foreach (var style in Enum.GetValues<DateStyle>())
            DateFormatCombo.Items.Add(new ComboBoxItem { Content = DateDisplay.Label(style, DateTime.Today), Tag = style });
        DateFormatCombo.SelectedItem = DateFormatCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is DateStyle s && s == chosenDate);

        var vm = ViewModel;
        if (vm == null) return;
        var settings = vm.Settings;

        string theme = ThemePolicy.Normalize(settings.CapsuleTheme);
        ThemeMatchaRadio.IsChecked = theme == ThemePolicy.Matcha;
        ThemeHojichaRadio.IsChecked = theme == ThemePolicy.Hojicha;
        ThemeKuroNightRadio.IsChecked = theme == ThemePolicy.KuroNight;
        ThemePenguinRadio.IsChecked = theme == ThemePolicy.Penguin;
        ThemeDefaultRadio.IsChecked = theme == ThemePolicy.Default;
        bool notch = string.Equals(settings.DockStyle, "Notch", StringComparison.OrdinalIgnoreCase);
        DockNotchRadio.IsChecked = notch;
        DockFloatingRadio.IsChecked = !notch;
        var vis = DockVisibilityPolicy.Parse(settings.DockVisibilityMode);
        VisibilityAlwaysRadio.IsChecked = vis == DockVisibilityMode.Always;
        VisibilityAutoHideRadio.IsChecked = vis == DockVisibilityMode.AutoHide;
        VisibilityAutoHideMaxRadio.IsChecked = vis == DockVisibilityMode.AutoHideMaximized;
        VisibilityMascotOnlyRadio.IsChecked = vis == DockVisibilityMode.MascotOnly;
        VisibilityMinimalDotRadio.IsChecked = vis == DockVisibilityMode.MinimalDot;
        int chosen = vm.InterfaceScalePercent;
        ScaleCombo.SelectedItem = ScaleCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is int p && p == chosen);
        ScaleRow.Validation = vm.IsInterfaceScaleLimited ? $"Limited to {vm.EffectiveInterfaceScalePercent}% on this display." : "";
        if (!TopMarginBox.IsKeyboardFocused) TopMarginBox.Text = settings.TopMargin.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void Scale_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        if (ScaleCombo.SelectedItem is ComboBoxItem { Tag: int percent } && ViewModel != null) ViewModel.InterfaceScalePercent = percent;
    }



    private void ScaleDown_Click(object sender, RoutedEventArgs e) => ViewModel?.StepInterfaceScale(-1);
    private void ScaleUp_Click(object sender, RoutedEventArgs e) => ViewModel?.StepInterfaceScale(1);

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        string theme = ThemeMatchaRadio.IsChecked == true ? ThemePolicy.Matcha
                     : ThemeHojichaRadio.IsChecked == true ? ThemePolicy.Hojicha
                     : ThemeKuroNightRadio.IsChecked == true ? ThemePolicy.KuroNight
                     : ThemePenguinRadio.IsChecked == true ? ThemePolicy.Penguin
                     : ThemePolicy.Default;
        ViewModel?.UpdateSettings(x => x.CapsuleTheme = theme, SettingsApply.Theme);
    }

    private void DockStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        string style = DockNotchRadio.IsChecked == true ? "Notch" : "Floating";
        ViewModel?.UpdateSettings(x => x.DockStyle = style, SettingsApply.Reposition);
    }

    private void DockVisibility_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        string mode = VisibilityAutoHideRadio.IsChecked == true ? nameof(DockVisibilityMode.AutoHide)
                    : VisibilityAutoHideMaxRadio.IsChecked == true ? nameof(DockVisibilityMode.AutoHideMaximized)
                    : VisibilityMascotOnlyRadio.IsChecked == true ? nameof(DockVisibilityMode.MascotOnly)
                    : VisibilityMinimalDotRadio.IsChecked == true ? nameof(DockVisibilityMode.MinimalDot)
                    : nameof(DockVisibilityMode.Always);
        ViewModel?.ApplyDockVisibilityMode(mode);
    }

    private void TopMargin_LostFocus(object sender, RoutedEventArgs e) => CommitTopMargin();

    private void TopMargin_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitTopMargin();
        e.Handled = true;
    }

    private void CommitTopMargin()
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        TopMarginRow.Validation = "";
        if (!SettingsValidation.TryParseTopMargin(TopMarginBox.Text, out double margin))
        {
            TopMarginRow.Validation = $"Enter a number from {SettingsValidation.TopMarginMin:0} to {SettingsValidation.TopMarginMax:0}. Keeping {ViewModel.Settings.TopMargin:0.##}.";
            return;
        }
        if (margin != ViewModel.Settings.TopMargin)
            ViewModel.UpdateSettings(x => x.TopMargin = margin, SettingsApply.Reposition);
    }

    private void PositionPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn) return;
        double? ratio = DockVisibilityPolicy.PresetHorizontalRatio(btn.Tag as string);
        ViewModel?.UpdateSettings(x => x.IslandHorizontalRatio = ratio, SettingsApply.Reposition);
    }

    private void DateFormat_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        if (DateFormatCombo.SelectedItem is ComboBoxItem { Tag: DateStyle style }) ViewModel?.UpdateSettings(x => x.DateFormat = style.ToString());
    }

    private void Startup_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel == null) return;
        StartupRow.Validation = "";
        StartupCheck.IsEnabled = false;
        try
        {
            bool enabled = await StartupService.ToggleAsync();
            ViewModel.UpdateSettings(x => x.StartWithWindows = enabled);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", ex);
            StartupRow.Validation = "Could not change startup: " + ex.Message;
        }
        finally
        {
            StartupCheck.IsEnabled = true;
            StartupCheck.IsChecked = ViewModel.Settings.StartWithWindows;
        }
    }, "Settings");
}
