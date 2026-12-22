using System;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using ComboBox = System.Windows.Controls.ComboBox;

namespace MochiDock.Views.Settings.Sections;

/// <summary>City, weather and prayer settings. Writes go through <see cref="MainViewModel.UpdateSettings"/>; the prayer switches and sound bind to the view model.</summary>
public partial class LocationSectionView : SettingsSectionBase
{
    private static readonly int[] PrayerApproachChoices = { 0, 5, 10, 15, 20, 30, 60 };
    private static readonly int[] PrayerElapsedChoices = { 0, 10, 15, 20, 30, 45, 60 };
    private static readonly int[] PrayerAlternateChoices = { 0, 5, 10, 15, 30, 60 };

    private int _checkRequest;
    private bool _taskbarListsPopulated;

    public LocationSectionView()
    {
        InitializeComponent();
        Loaded += (_, _) => { PrayerAudio.PlaybackStateChanged += OnPlaybackStateChanged; UpdatePlaybackUi(); };
        Unloaded += (_, _) => PrayerAudio.PlaybackStateChanged -= OnPlaybackStateChanged;
    }

    private void OnPlaybackStateChanged() => Dispatcher.BeginInvoke(UpdatePlaybackUi);

    private void UpdatePlaybackUi()
    {
        if (ViewModel == null) return;
        bool isSilent = ViewModel.PrayerSoundMode == "Silent";
        bool isAdzan = ViewModel.PrayerSoundMode == "Adzan";
        AdzanFileRow.Visibility = isAdzan ? Visibility.Visible : Visibility.Collapsed;
        PrayerVolumeRow.IsEnabled = !isSilent;
        PreviewSoundBtn.IsEnabled = !isSilent;
        PreviewSoundBtn.Content = PrayerAudio.IsPlaying ? "Stop" : "Preview";
    }

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        var settings = vm.Settings;
        if (!CityBox.IsKeyboardFocused) CityBox.Text = string.IsNullOrWhiteSpace(settings.WeatherCity) ? "Tokyo" : settings.WeatherCity;
        EnsureTaskbarComboLists();
        Select(MethodCombo, string.IsNullOrWhiteSpace(settings.PrayerCalculationMethod) ? "MWL" : settings.PrayerCalculationMethod);
        Select(SoundCombo, vm.PrayerSoundMode);
        UpdateAdzanFileText(vm.PrayerAudioPath);
        if (!PrayerVolumeSlider.IsMouseCaptureWithin)
        {
            PrayerVolumeSlider.Value = vm.PrayerAudioVolume;
            PrayerVolumeText.Text = $"{vm.PrayerAudioVolume}%";
        }
        UpdatePlaybackUi();
        Select(RamadanOffsetCombo, vm.Fasting.Data.RamadanStartOffsetDays.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SelectInt(ImsakReminderCombo, RamadanClock.NormalizeReminder(settings.ImsakReminderMinutes), "min before");
        Select(PrayerDisplayCombo, vm.Taskbar.PrayerDisplay);
        SelectInt(PrayerAlternateCombo, TaskbarStyle.ClampPrayerAlternateSeconds(vm.Taskbar.PrayerAlternateSeconds), "seconds");
        SelectInt(PrayerApproachCombo, TaskbarStyle.ClampPrayerWindowMinutes(vm.Taskbar.PrayerApproachMinutes), "min");
        SelectInt(PrayerElapsedCombo, TaskbarStyle.ClampPrayerWindowMinutes(vm.Taskbar.PrayerElapsedMinutes), "min");
        Select(PrayerAlertStyleCombo, vm.Taskbar.PrayerAlertStyle);
    }

    private void EnsureTaskbarComboLists()
    {
        if (_taskbarListsPopulated) return;
        _taskbarListsPopulated = true;

        PrayerDisplayCombo.Items.Add(new ComboBoxItem { Content = "Time & remaining (Asr 15:20 / in 1h 25m)", Tag = "TimeAndRemaining" });
        PrayerDisplayCombo.Items.Add(new ComboBoxItem { Content = "Remaining only (Asr / in 1h 25m)", Tag = "Remaining" });
        PrayerDisplayCombo.Items.Add(new ComboBoxItem { Content = "Time only (Asr / 15:20)", Tag = "Time" });

        foreach (int min in RamadanClock.ReminderChoices)
            ImsakReminderCombo.Items.Add(new ComboBoxItem { Content = min <= 0 ? "Off" : $"{min} min before", Tag = min });
        foreach (int sec in PrayerAlternateChoices)
            PrayerAlternateCombo.Items.Add(new ComboBoxItem { Content = sec <= 0 ? "Off" : $"{sec} seconds", Tag = sec });
        foreach (int min in PrayerApproachChoices)
            PrayerApproachCombo.Items.Add(new ComboBoxItem { Content = min <= 0 ? "Off" : $"{min} min", Tag = min });
        foreach (int min in PrayerElapsedChoices)
            PrayerElapsedCombo.Items.Add(new ComboBoxItem { Content = min <= 0 ? "Off" : $"{min} min", Tag = min });

        PrayerAlertStyleCombo.Items.Add(new ComboBoxItem { Content = "Tinted pill", Tag = "Pill" });
        PrayerAlertStyleCombo.Items.Add(new ComboBoxItem { Content = "Tinted pill (pulsing)", Tag = "PillPulse" });
        PrayerAlertStyleCombo.Items.Add(new ComboBoxItem { Content = "Text only", Tag = "TextOnly" });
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

    private void ImsakReminder_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (ImsakReminderCombo.SelectedItem is ComboBoxItem { Tag: int minutes } && minutes != ViewModel.Settings.ImsakReminderMinutes)
            ViewModel.UpdateSettings(x => x.ImsakReminderMinutes = minutes);
    }

    private void RamadanOffset_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (RamadanOffsetCombo.SelectedItem is ComboBoxItem { Tag: string tag } &&
            int.TryParse(tag, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int days))
            ViewModel.SetRamadanOffset(days);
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

    private void City_LostFocus(object sender, RoutedEventArgs e) => CommitCity();

    private void City_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitCity();
        e.Handled = true;
    }

    private void CommitCity()
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        string city = string.IsNullOrWhiteSpace(CityBox.Text) ? "Tokyo" : CityBox.Text.Trim();
        if (!string.Equals(ViewModel.Settings.WeatherCity, city, StringComparison.OrdinalIgnoreCase))
            ViewModel.UpdateSettings(x => x.WeatherCity = city, SettingsApply.Weather | SettingsApply.PrayerLocation);
    }

    private async void CheckCity_Click(object sender, RoutedEventArgs e)
    {
        string query = CityBox.Text.Trim();
        if (query.Length == 0)
        {
            Show("Type a city, district or ward name first.", "IslandNegativeBrush");
            return;
        }
        if (ViewModel == null) return;
        int request = ++_checkRequest;
        CheckCityBtn.IsEnabled = false;
        Show($"Searching for '{query}'…", "IslandStatusBrush");
        try
        {
            var result = await ViewModel.ResolveLocationAsync(query);
            if (request != _checkRequest) return;
            if (result.Success)
            {
                Show($"✓ Resolved: {result.DisplayName} ({result.Latitude:0.00}°, {result.Longitude:0.00}°)", "IslandPositiveBrush");
                if (ViewModel != null && !string.Equals(ViewModel.Settings.WeatherCity, query, StringComparison.Ordinal))
                    ViewModel.UpdateSettings(x => x.WeatherCity = query, SettingsApply.Weather | SettingsApply.PrayerLocation);
            }
            else Show($"✕ '{query}' was not found. Try adding the city or country, for example 'Shibuya, Tokyo' or 'Serpong, Indonesia'.", "IslandNegativeBrush");
        }
        catch (Exception ex)
        {
            if (request == _checkRequest) Show($"Could not check the city: {ex.Message}", "IslandNegativeBrush");
        }
        finally
        {
            if (request == _checkRequest) CheckCityBtn.IsEnabled = true;
        }
    }

    private void Show(string text, string brushKey)
    {
        CityResultText.Text = text;
        CityResultText.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
    }

    private void Method_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (MethodCombo.SelectedItem is ComboBoxItem { Tag: string tag } && tag != ViewModel.Settings.PrayerCalculationMethod)
            ViewModel.UpdateSettings(x => x.PrayerCalculationMethod = tag, SettingsApply.PrayerLocation);
    }

    private void Sound_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (SoundCombo.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            ViewModel.PrayerSoundMode = tag;
            UpdatePlaybackUi();
        }
    }

    private void PreviewSound_Click(object sender, RoutedEventArgs e)
    {
        if (PrayerAudio.IsPlaying)
        {
            PrayerAudio.Stop();
            return;
        }
        ViewModel?.PreviewPrayerSound();
    }

    private void ChooseAdzanFile_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose Adzan audio file",
            Filter = "Audio files (*.mp3;*.wav;*.m4a;*.wma)|*.mp3;*.wav;*.m4a;*.wma|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() == true)
        {
            ViewModel.PrayerAudioPath = dialog.FileName;
            UpdateAdzanFileText(dialog.FileName);
            AdzanFileRow.Validation = "";
        }
    }

    private void ClearAdzanFile_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ViewModel.PrayerAudioPath = "";
        UpdateAdzanFileText("");
    }

    private void UpdateAdzanFileText(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            AdzanFileText.Text = "No file selected (falls back to Tone)";
            ClearAdzanBtn.Visibility = Visibility.Collapsed;
            return;
        }
        bool exists = System.IO.File.Exists(path);
        AdzanFileText.Text = exists ? System.IO.Path.GetFileName(path) : $"{System.IO.Path.GetFileName(path)} (missing)";
        AdzanFileText.ToolTip = path;
        ClearAdzanBtn.Visibility = Visibility.Visible;
    }

    private void PrayerVolume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int vol = (int)Math.Round(Math.Clamp(PrayerVolumeSlider.Value, 0, 100));
        PrayerVolumeText.Text = $"{vol}%";
        if (!IsLoaded || Loading || ViewModel == null) return;
        ViewModel.PrayerAudioVolume = vol;
    }
}
