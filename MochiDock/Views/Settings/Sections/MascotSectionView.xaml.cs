using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Controls;
using MochiDock.Core;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Mascot character, status badge style with live preview, expressions and birthday.</summary>
public partial class MascotSectionView : SettingsSectionBase
{
    private sealed class MascotTileItem : INotifyPropertyChanged
    {
        private string _subtitle;
        private bool _isSelected;
        public string Choice { get; }
        public string Title { get; }
        public string AutomationName { get; }
        public MascotKind? FixedKind { get; }
        public MascotControl? Control { get; set; }

        public string Subtitle
        {
            get => _subtitle;
            set { if (_subtitle == value) return; _subtitle = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Subtitle))); }
        }

        public bool IsSelected
        {
            get => _isSelected;
            set { if (_isSelected == value) return; _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); }
        }

        public MascotTileItem(string choice, string title, string subtitle, string automationName, MascotKind? fixedKind)
        {
            Choice = choice;
            Title = title;
            _subtitle = subtitle;
            AutomationName = automationName;
            FixedKind = fixedKind;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly MascotTileItem[] _tiles =
    [
        new(MascotChoice.Auto, "Auto", "Follows theme", "Auto mascot", null),
        new(MascotChoice.Mochi, "Mochi", "Classic grey", "Mochi", MascotKind.Mochi),
        new(MascotChoice.MatchaMochi, "Matcha Mochi", "Matcha green", "Matcha Mochi", MascotKind.MatchaMochi),
        new(MascotChoice.HojichaMochi, "Hojicha Mochi", "Roasted tan", "Hojicha Mochi", MascotKind.HojichaMochi),
        new(MascotChoice.Kuro, "Kuro", "Black cat", "Kuro", MascotKind.Kuro),
        new(MascotChoice.Shiro, "Shiro", "White cat", "Shiro", MascotKind.Shiro),
        new(MascotChoice.PenguinMochi, "Pengu", "Charcoal & amber", "Pengu", MascotKind.PenguinMochi),
        new(MascotChoice.Usagi, "Usagi", "Bunny mochi", "Usagi", MascotKind.Usagi),
        new(MascotChoice.Shiba, "Shiba", "Golden shiba", "Shiba", MascotKind.Shiba),
        new(MascotChoice.Kuma, "Kuma", "Cocoa bear", "Kuma", MascotKind.Kuma),
    ];

    public MascotSectionView()
    {
        InitializeComponent();
        MascotTilesList.ItemsSource = _tiles;
        InitPreviewMoods();
    }

    private void InitPreviewMoods()
    {
        var items = new (string Label, MascotMood Mood)[]
        {
            ("New message (!)", MascotMood.Alert),
            ("Coffee (cup)", MascotMood.Coffee),
            ("Sleeping (Z)", MascotMood.Sleeping),
            ("Rainy (umbrella)", MascotMood.Rainy),
            ("Sunny", MascotMood.Sunny),
            ("Victory (trophy)", MascotMood.Victory),
            ("Low battery", MascotMood.Drained),
            ("Overdue (clock)", MascotMood.Angry),
            ("Focusing (Focus timer)", MascotMood.Studying),
            ("Gaming (Neko controller)", MascotMood.Focused),
            ("Meeting (Neko mic)", MascotMood.Meeting),
            ("Gym / Workout (dumbbell)", MascotMood.Workout),
            ("Eating / Lunch (utensils)", MascotMood.Eating),
            ("Working (briefcase)", MascotMood.Working),
            ("Prayer (bell)", MascotMood.Praying),
        };
        foreach (var (label, mood) in items)
            PreviewMoodCombo.Items.Add(new ComboBoxItem { Content = label, Tag = mood });
        PreviewMoodCombo.SelectedIndex = 0;
    }

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        var settings = vm.Settings;

        string mascot = MascotChoice.Normalize(settings.Mascot);
        foreach (var tile in _tiles)
            tile.IsSelected = mascot == tile.Choice;

        var badgeStyle = MascotBadge.ParseStyle(settings.MascotBadgeStyle);
        BadgeCharmRadio.IsChecked = badgeStyle == MascotBadgeStyle.Charm;
        BadgeBubbleRadio.IsChecked = badgeStyle == MascotBadgeStyle.Bubble;
        BadgeStickerRadio.IsChecked = badgeStyle == MascotBadgeStyle.Sticker;
        BadgeOffRadio.IsChecked = badgeStyle == MascotBadgeStyle.Off;

        MouthKuroCheck.IsChecked = MascotMouthPolicy.ShouldShow(MascotKind.Kuro, settings.ShowCatMouth, settings.MascotMouths);
        MouthShiroCheck.IsChecked = MascotMouthPolicy.ShouldShow(MascotKind.Shiro, settings.ShowCatMouth, settings.MascotMouths);
        MouthPenguCheck.IsChecked = MascotMouthPolicy.ShouldShow(MascotKind.PenguinMochi, settings.ShowCatMouth, settings.MascotMouths);
        MouthUsagiCheck.IsChecked = MascotMouthPolicy.ShouldShow(MascotKind.Usagi, settings.ShowCatMouth, settings.MascotMouths);
        MouthShibaCheck.IsChecked = MascotMouthPolicy.ShouldShow(MascotKind.Shiba, settings.ShowCatMouth, settings.MascotMouths);
        MouthKumaCheck.IsChecked = MascotMouthPolicy.ShouldShow(MascotKind.Kuma, settings.ShowCatMouth, settings.MascotMouths);
        ExpressiveCheck.IsChecked = settings.ExpressiveMochi;
        LoadBirthday(settings.BirthdayMonthDay);

        EnableCompanionCheck.IsChecked = settings.EnableDesktopCompanion;
        var compSize = DesktopCompanion.ParseSize(settings.CompanionSize);
        CompanionSizeSmallRadio.IsChecked = compSize == CompanionSize.Small;
        CompanionSizeMediumRadio.IsChecked = compSize == CompanionSize.Medium;
        CompanionSizeLargeRadio.IsChecked = compSize == CompanionSize.Large;
        CompanionSpeechCheck.IsChecked = settings.CompanionSpeechBubbles;
        CompanionLockCheck.IsChecked = settings.CompanionLockPosition;
        UpdateCompanionSubOptionsEnabled(settings.EnableDesktopCompanion);

        RefreshMascotTiles();
        RefreshPreview();
    }

    private void TileMascot_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not MascotControl control || control.DataContext is not MascotTileItem item) return;
        item.Control = control;
        if (ViewModel == null) return;
        var theme = MascotControl.ToMascotTheme(ViewModel.Settings.CapsuleTheme);
        var autoKind = MascotChoice.Resolve(MascotChoice.Auto, ViewModel.Settings.CapsuleTheme);
        control.KindOverride = item.FixedKind;
        control.ApplyTheme(theme, item.FixedKind ?? autoKind);
        control.Mood = MascotMood.Idle;
    }

    private void RefreshMascotTiles()
    {
        var vm = ViewModel;
        if (vm == null) return;

        var theme = MascotControl.ToMascotTheme(vm.Settings.CapsuleTheme);
        var autoKind = MascotChoice.Resolve(MascotChoice.Auto, vm.Settings.CapsuleTheme);
        _tiles[0].Subtitle = autoKind switch
        {
            MascotKind.MatchaMochi => "Theme · Matcha",
            MascotKind.HojichaMochi => "Theme · Hojicha",
            MascotKind.Kuro => "Theme · Kuro",
            MascotKind.Shiro => "Theme · Shiro",
            MascotKind.PenguinMochi => "Theme · Pengu",
            _ => "Theme · Mochi",
        };

        foreach (var tile in _tiles)
        {
            if (tile.Control == null) continue;
            tile.Control.KindOverride = tile.FixedKind;
            tile.Control.ApplyTheme(theme, tile.FixedKind ?? autoKind);
            tile.Control.Mood = MascotMood.Idle;
        }
    }

    private void RefreshPreview()
    {
        var vm = ViewModel;
        if (vm == null) return;

        var theme = MascotControl.ToMascotTheme(vm.Settings.CapsuleTheme);
        var kind = MascotChoice.Resolve(vm.Settings.Mascot, vm.Settings.CapsuleTheme);
        var style = MascotBadge.ParseStyle(vm.Settings.MascotBadgeStyle);
        var mood = (PreviewMoodCombo.SelectedItem as ComboBoxItem)?.Tag is MascotMood m ? m : MascotMood.Alert;

        foreach (var preview in new[] { PreviewCompact, PreviewExpanded, PreviewLarge })
        {
            preview.BadgeStyleOverride = style;
            preview.ApplyTheme(theme, kind);
            preview.Mood = mood;
        }
        PreviewCompactBadge.BadgeStyleOverride = style;
        PreviewCompactBadge.ApplyTheme(theme, kind);
        PreviewCompactBadge.Mood = mood;
    }

    private void PreviewMood_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshPreview();
    }

    private void MascotTile_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        if (sender is System.Windows.Controls.RadioButton { Tag: string choice })
        {
            ViewModel?.ApplyMascotChoice(choice);
            RefreshMascotTiles();
            RefreshPreview();
        }
    }

    private void BadgeStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        if (sender is System.Windows.Controls.RadioButton { Tag: string style })
        {
            ViewModel?.ApplyMascotBadgeStyle(style);
            RefreshPreview();
        }
    }

    private void MascotMouth_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || sender is not CheckBox cb || cb.Tag is not string rawKind) return;
        if (!Enum.TryParse<MascotKind>(rawKind, out var kind)) return;
        ViewModel?.ApplyMascotMouth(kind, cb.IsChecked == true);
        RefreshMascotTiles();
        RefreshPreview();
    }

    private void Expressive_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = ExpressiveCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.ExpressiveMochi = on);
    }

    // Month and day pickers; "None" in either clears the birthday. The month list is built once.
    private void LoadBirthday(string? monthDay)
    {
        if (BirthdayMonthCombo.Items.Count == 0)
        {
            BirthdayMonthCombo.Items.Add(new ComboBoxItem { Content = "None", Tag = 0 });
            for (int m = 1; m <= 12; m++)
                BirthdayMonthCombo.Items.Add(new ComboBoxItem { Content = CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(m), Tag = m });
            BirthdayDayCombo.Items.Add(new ComboBoxItem { Content = "-", Tag = 0 });
            for (int d = 1; d <= 31; d++) BirthdayDayCombo.Items.Add(new ComboBoxItem { Content = d.ToString(CultureInfo.InvariantCulture), Tag = d });
        }
        var parsed = MascotTriggers.ParseMonthDay(monthDay);
        BirthdayMonthCombo.SelectedIndex = parsed?.Month ?? 0;
        BirthdayDayCombo.SelectedIndex = parsed?.Day ?? 0;
    }

    private void Birthday_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        int month = (BirthdayMonthCombo.SelectedItem as ComboBoxItem)?.Tag is int m ? m : 0;
        int day = (BirthdayDayCombo.SelectedItem as ComboBoxItem)?.Tag is int d ? d : 0;
        if (month == 0 || day == 0)
        {
            BirthdayRow.Validation = month == 0 && day == 0 ? "" : "Choose both a month and a day.";
            if (month == 0 && day == 0) { ViewModel?.UpdateSettings(x => x.BirthdayMonthDay = ""); ViewModel?.RefreshCountdowns(); }
            return;
        }
        string value = $"{month:00}-{day:00}";
        if (MascotTriggers.ParseMonthDay(value) == null) { BirthdayRow.Validation = "That day does not exist in this month."; return; }
        BirthdayRow.Validation = "";
        ViewModel?.UpdateSettings(x => x.BirthdayMonthDay = value);
        ViewModel?.RefreshCountdowns();   // the birthday countdown moves with it
        ViewModel?.RefreshDayFace();
    }

    private void UpdateCompanionSubOptionsEnabled(bool enabled)
    {
        CompanionSizeRow.IsEnabled = enabled;
        CompanionSpeechRow.IsEnabled = enabled;
        CompanionLockRow.IsEnabled = enabled;
        CompanionResetRow.IsEnabled = enabled;
    }

    private void EnableCompanion_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = EnableCompanionCheck.IsChecked == true;
        UpdateCompanionSubOptionsEnabled(on);
        ViewModel?.UpdateSettings(x => x.EnableDesktopCompanion = on, MochiDock.ViewModels.SettingsApply.Companion);
    }

    private void CompanionSize_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        if (sender is System.Windows.Controls.RadioButton { Tag: string size })
            ViewModel?.UpdateSettings(x => x.CompanionSize = size, MochiDock.ViewModels.SettingsApply.Companion);
    }

    private void CompanionSpeech_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = CompanionSpeechCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.CompanionSpeechBubbles = on, MochiDock.ViewModels.SettingsApply.Companion);
    }

    private void CompanionLock_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = CompanionLockCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.CompanionLockPosition = on, MochiDock.ViewModels.SettingsApply.Companion);
    }

    private void ResetCompanionPosition_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.UpdateSettings(x =>
        {
            x.CompanionLeft = null;
            x.CompanionTop = null;
        }, MochiDock.ViewModels.SettingsApply.Companion);
    }
}
