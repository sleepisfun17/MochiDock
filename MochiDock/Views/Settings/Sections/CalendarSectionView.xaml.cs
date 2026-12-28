using System.Globalization;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// Connected calendar feed links (kept together in the DPAPI store by <see cref="CalendarFeedService"/>) and calendar display options.
/// Saved links are never shown again; each calendar shows its colour dot, name, live status, colour selector, and Remove button.
/// </summary>
public partial class CalendarSectionView : SettingsSectionBase
{
    private CalendarFeedService? _calendar;
    private HolidayUpdateService? _holidays;
    private bool _syncingColors;

    public CalendarSectionView()
    {
        InitializeComponent();
        PopulateColorCombo(ColorCombo);
        SecondClockCombo.ItemsSource = SecondClock.Cities.Prepend("Off").ToList();
        Unloaded += (s, e) => { Detach(); DetachMyDays(); };
    }

    private static void PopulateColorCombo(ComboBox combo)
    {
        combo.Items.Clear();
        foreach (string key in CalendarFeedPolicy.ColorKeys)
            combo.Items.Add(key);
        combo.SelectedIndex = 0;
    }

    protected override void LoadFromSettings()
    {
        LoadBirthday(ViewModel?.Settings.BirthdayMonthDay);
        var service = ViewModel?.CalendarFeed;
        if (!ReferenceEquals(service, _calendar))
        {
            Detach();
            _calendar = service;
            if (_calendar != null) _calendar.Changed += OnCalendarChanged;
        }
        RefreshStatus();
        if (!ReferenceEquals(ViewModel?.HolidayUpdates, _holidays))
        {
            if (_holidays != null) _holidays.Changed -= OnHolidaysChanged;
            _holidays = ViewModel?.HolidayUpdates;
            if (_holidays != null) _holidays.Changed += OnHolidaysChanged;
        }
        RefreshHolidayStatus();
        LoadMyDays();
        LoadWorldClock();
        if (ViewModel != null)
        {
            LoadReminders(ViewModel.Settings);
            LoadPrimaryHoliday(ViewModel.Settings);
            string city = SecondClock.Normalize(ViewModel.Settings.SecondClockCity);
            SecondClockCombo.SelectedItem = city.Length == 0 ? "Off" : city;
            FinishedTasksCombo.SelectedIndex = Math.Max(0, FinishedTasks.DayChoices.ToList().IndexOf(ViewModel.Settings.RemoveFinishedTasksAfterDays));
        }
    }

    private void LoadPrimaryHoliday(MochiDock.Models.AppSettings settings)
    {
        string norm = HolidayEngine.NormalizePrimaryCountry(settings.PrimaryHolidayCountry);
        foreach (ComboBoxItem item in PrimaryHolidayCombo.Items)
        {
            if (string.Equals(item.Tag as string, norm, StringComparison.Ordinal))
            {
                PrimaryHolidayCombo.SelectedItem = item;
                break;
            }
        }
        UpdatePrimaryHolidayEnabled(settings.ShowJapanHolidays, settings.ShowIndonesiaHolidays);
    }

    private void UpdatePrimaryHolidayEnabled(bool jp, bool id)
    {
        PrimaryHolidayRow.IsEnabled = jp && id;
        JointLeaveRow.IsEnabled = id;
    }

    private void OnHolidaysChanged() => Dispatcher.BeginInvoke(RefreshHolidayStatus);

    private void RefreshHolidayStatus()
    {
        bool checking = _holidays?.IsChecking == true;
        HolidayUpdateBtn.IsEnabled = _holidays != null && !checking;
        string missing = HolidayEngine.MissingText(DateTime.Today.Year + 1, JapanHolidaysCheck.IsChecked == true, IndonesiaHolidaysCheck.IsChecked == true);
        HolidayStatusText.Text = _holidays == null ? "" : _holidays.StatusText + (missing.Length > 0 ? " " + missing + "." : "");
    }

    private void HolidayUpdate_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        if (_holidays != null) await _holidays.CheckAsync();
    }, "Holidays");

    private void HolidayToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        UpdatePrimaryHolidayEnabled(JapanHolidaysCheck.IsChecked == true, IndonesiaHolidaysCheck.IsChecked == true);
        RefreshHolidayStatus();
    }

    private void PrimaryHoliday_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PrimaryHolidayCombo.SelectedItem is ComboBoxItem { Tag: string tag })
            ViewModel.PrimaryHolidayCountry = tag;
    }

    // ---- Reminders (events and tasks with a due time) -------------------------------------------------------------------

    private void LoadReminders(MochiDock.Models.AppSettings settings)
    {
        RemindersCheck.IsChecked = settings.EnableAgendaReminders;
        SelectLead(AgendaReminderPolicy.NormalizeLead(settings.AgendaReminderLeadMinutes));
        LeadCombo.IsEnabled = settings.EnableAgendaReminders;
        HiddenFallbackCombo.IsEnabled = settings.EnableAgendaReminders;
        OverdueCheck.IsChecked = settings.RemindOverdueTasks;
        OverdueCheck.IsEnabled = settings.EnableAgendaReminders;
        foreach (ComboBoxItem item in HiddenFallbackCombo.Items)
            if ((item.Tag as string) == ReminderFallbackPolicy.NormalizeMode(settings.HiddenReminderFallback)) { HiddenFallbackCombo.SelectedItem = item; break; }
    }

    private void SecondClock_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null || SecondClockCombo.SelectedItem is not string city) return;
        ViewModel.SecondClockCity = SecondClock.Normalize(city);
    }

    // The combo lists FinishedTasks.DayChoices in the same order.
    private void FinishedTasks_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null || FinishedTasksCombo.SelectedIndex < 0) return;
        int days = FinishedTasks.DayChoices[FinishedTasksCombo.SelectedIndex];
        if (days != ViewModel.Settings.RemoveFinishedTasksAfterDays) ViewModel.UpdateSettings(x => x.RemoveFinishedTasksAfterDays = days);
    }

    private void SelectLead(int minutes)
    {
        foreach (ComboBoxItem item in LeadCombo.Items)
            if ((item.Tag as string) == minutes.ToString()) { LeadCombo.SelectedItem = item; return; }
        LeadCombo.SelectedIndex = 2;
    }

    private void Reminders_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = RemindersCheck.IsChecked == true;
        LeadCombo.IsEnabled = on;
        HiddenFallbackCombo.IsEnabled = on;
        OverdueCheck.IsEnabled = on;
        ViewModel?.UpdateSettings(x => x.EnableAgendaReminders = on, SettingsApply.Reminders);
    }

    private void Lead_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (LeadCombo.SelectedItem is ComboBoxItem { Tag: string tag } && int.TryParse(tag, out int minutes))
        {
            int lead = AgendaReminderPolicy.NormalizeLead(minutes);
            if (lead != ViewModel.Settings.AgendaReminderLeadMinutes)
                ViewModel.UpdateSettings(x => x.AgendaReminderLeadMinutes = lead, SettingsApply.Reminders);
        }
    }

    private void Overdue_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = OverdueCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.RemindOverdueTasks = on);
    }

    private void HiddenFallback_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (HiddenFallbackCombo.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            string mode = ReminderFallbackPolicy.NormalizeMode(tag);
            if (mode != ReminderFallbackPolicy.NormalizeMode(ViewModel.Settings.HiddenReminderFallback)) ViewModel.UpdateSettings(x => x.HiddenReminderFallback = mode);
        }
    }

    private void Detach()
    {
        if (_calendar != null) _calendar.Changed -= OnCalendarChanged;
        _calendar = null;
        if (_holidays != null) _holidays.Changed -= OnHolidaysChanged;
        _holidays = null;
    }

    private void OnCalendarChanged() => Dispatcher.BeginInvoke(RefreshStatus);

    private void RefreshStatus()
    {
        var feeds = _calendar?.Feeds ?? Array.Empty<CalendarFeedInfo>();
        bool hasFeeds = feeds.Count > 0;
        EmptyFeedsText.Visibility = hasFeeds ? Visibility.Collapsed : Visibility.Visible;
        RefreshBtn.Visibility = hasFeeds ? Visibility.Visible : Visibility.Collapsed;
        AddBtn.IsEnabled = _calendar != null && LinkBox.Password.Trim().Length > 0 && feeds.Count < CalendarFeedPolicy.MaxFeeds;
        NameBox.IsEnabled = _calendar != null && feeds.Count < CalendarFeedPolicy.MaxFeeds;
        ColorCombo.IsEnabled = _calendar != null && feeds.Count < CalendarFeedPolicy.MaxFeeds;
        LinkBox.IsEnabled = _calendar != null && feeds.Count < CalendarFeedPolicy.MaxFeeds;

        if (string.IsNullOrWhiteSpace(NameBox.Text))
            ColorCombo.SelectedItem = CalendarFeedPolicy.PickNextColor(feeds.Select(f => f.Color));

        RebuildFeedRows(feeds);

        if (_calendar == null)
        {
            StatusText.Text = "Calendar unavailable";
            return;
        }
        bool refreshing = _calendar.IsRefreshing;
        RefreshBtn.IsEnabled = !refreshing;
        RefreshBtn.Content = refreshing ? "Refreshing…" : "Refresh all";
        StatusText.Text = hasFeeds ? _calendar.StatusText : "";
        StatusText.SetResourceReference(TextBlock.ForegroundProperty,
            _calendar.State == CalendarFeedState.Invalid ? "IslandNegativeBrush" : _calendar.State == CalendarFeedState.Updated ? "IslandPositiveBrush" : "IslandMutedInkBrush");
    }

    private void RebuildFeedRows(IReadOnlyList<CalendarFeedInfo> feeds)
    {
        FeedsPanel.Children.Clear();
        _syncingColors = true;
        try
        {
            foreach (var feed in feeds)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var dot = new Ellipse
                {
                    Width = 8,
                    Height = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0),
                };
                dot.SetResourceReference(Shape.FillProperty, CalendarFeedPolicy.BrushKey(feed.Color));
                Grid.SetColumn(dot, 0);
                row.Children.Add(dot);

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                info.Children.Add(new TextBlock
                {
                    Text = feed.Name,
                    Style = (Style)FindResource("CardBodyText"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                var stateBlock = new TextBlock
                {
                    Text = DescribeFeedState(feed),
                    Style = (Style)FindResource("CardCaptionText"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = string.IsNullOrEmpty(feed.Message) ? null : feed.Message,
                };
                stateBlock.SetResourceReference(TextBlock.ForegroundProperty,
                    feed.State == CalendarFeedState.Invalid ? "IslandNegativeBrush"
                    : feed.State == CalendarFeedState.Updated ? "IslandPositiveBrush"
                    : "IslandMutedInkBrush");
                info.Children.Add(stateBlock);
                Grid.SetColumn(info, 1);
                row.Children.Add(info);

                var colorBox = new ComboBox
                {
                    Width = 88,
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Style = (Style)FindResource("ModernDarkComboBox"),
                    Tag = feed,
                };
                PopulateColorCombo(colorBox);
                colorBox.SelectedItem = CalendarFeedPolicy.NormalizeColor(feed.Color);
                colorBox.SelectionChanged += FeedColor_SelectionChanged;
                Grid.SetColumn(colorBox, 2);
                row.Children.Add(colorBox);

                var removeBtn = new Button
                {
                    Content = "×",
                    FontSize = 15,
                    Width = 24,
                    Height = 24,
                    Padding = new Thickness(0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Style = (Style)FindResource("ActionButton"),
                    Tag = feed.Id,
                    ToolTip = "Disconnect this calendar",
                };
                System.Windows.Automation.AutomationProperties.SetName(removeBtn, $"Remove {feed.Name}");
                removeBtn.Click += RemoveFeed_Click;
                Grid.SetColumn(removeBtn, 3);
                row.Children.Add(removeBtn);

                FeedsPanel.Children.Add(row);
            }
        }
        finally { _syncingColors = false; }
    }

    private static string DescribeFeedState(CalendarFeedInfo feed) => feed.State switch
    {
        CalendarFeedState.Loading => "Loading…",
        CalendarFeedState.Updated => $"Updated {feed.UpdatedAt:HH:mm} · {feed.EventCount} events",
        CalendarFeedState.Offline => feed.UpdatedAt is { } at ? $"Offline · {at:HH:mm}" : "Offline",
        CalendarFeedState.Invalid => string.IsNullOrEmpty(feed.Message) ? "Link not accepted" : feed.Message,
        _ => "Not connected",
    };

    private void LinkBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        AddRow.Validation = "";
        int count = _calendar?.Feeds.Count ?? 0;
        AddBtn.IsEnabled = _calendar != null && LinkBox.Password.Trim().Length > 0 && count < CalendarFeedPolicy.MaxFeeds;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (_calendar == null || LinkBox.Password.Trim().Length == 0) return;
        AddRow.Validation = "";
        string? color = ColorCombo.SelectedItem as string;
        string error = _calendar.AddFeed(NameBox.Text, LinkBox.Password, color);
        if (error.Length > 0)
        {
            AddRow.Validation = error;
            return;
        }
        NameBox.Clear();
        LinkBox.Clear(); // the link is a secret: never leave it in the box once saved
        RefreshStatus();
    }

    private void FeedColor_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingColors || _calendar == null) return;
        if (sender is ComboBox { Tag: CalendarFeedInfo feed, SelectedItem: string chosen })
            _calendar.UpdateFeed(feed.Id, feed.Name, chosen);
    }

    private void RemoveFeed_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
        {
            AddRow.Validation = "";
            string error = _calendar?.RemoveFeed(id) ?? "";
            if (!string.IsNullOrEmpty(error)) AddRow.Validation = error;
            RefreshStatus();
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (_calendar == null) return;
        await MochiDock.Controls.RefreshFeedback.RunAsync(RefreshBtn, async () => await _calendar.RefreshAsync(force: true));
        RefreshStatus();
    }, "CalendarSection");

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
}
