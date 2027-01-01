using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Threading;
using Key = System.Windows.Input.Key;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.Views.Cards;

/// <summary>One line of the day's agenda: a calendar event or a task due that day.</summary>
public sealed class AgendaRow
{
    public string TimeText { get; init; } = "";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    /// <summary>A plain string, or a ready-made hover card (<see cref="ScheduleCardViews"/>) for events and tasks.</summary>
    public object? RowToolTip { get; init; }
    /// <summary>The calendar event behind this row, or null for a task.</summary>
    public AgendaEvent? Event { get; init; }
    /// <summary>The task behind this row, or null for a calendar event.</summary>
    public Models.TodoTaskItem? Task { get; init; }
    /// <summary>The planned or done fast behind this row.</summary>
    public DateTime? FastDate { get; init; }
    /// <summary>The day this row is listed under.</summary>
    public DateTime Day { get; set; }
    /// <summary>In the next 7 days and in search results: the day's name above its first row.</summary>
    public string? DayHeader { get; set; }
    public Visibility DayHeaderVisibility => DayHeader == null ? Visibility.Collapsed : Visibility.Visible;
    public bool FastDone { get; init; }
    public bool IsDone => Task?.IsCompleted == true || FastDone;
    public Visibility TaskVisibility => Task == null ? Visibility.Collapsed : Visibility.Visible;
    // Tasks and fasts share the checkbox. A fast on a later day cannot be ticked yet.
    public Visibility CheckVisibility => Task != null || FastDate != null ? Visibility.Visible : Visibility.Collapsed;
    public bool CheckEnabled => FastDate is not { } day || day <= DateTime.Today;
    /// <summary>Rows without a time ("—") drop the time column so the title gets the width.</summary>
    public Visibility TimeVisibility => TimeText is "" or "—" ? Visibility.Collapsed : Visibility.Visible;
    public TextDecorationCollection? TitleDecorations => IsDone ? TextDecorations.Strikethrough : null;
    public string? JoinUrl { get; init; }
    /// <summary>The first web link in the task's note.</summary>
    public string? LinkUrl => Task != null && TaskNote.Links(Task.Note) is [var first, ..] ? first : null;
    public Visibility LinkVisibility => LinkUrl == null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility NoteVisibility => Task?.Note == null ? Visibility.Collapsed : Visibility.Visible;
    /// <summary>"2/3" for a task with a checklist; its steps are listed under it while they are open.</summary>
    public string StepsText => Task?.Steps is { } steps ? $"{steps.Count(s => s.Done)}/{steps.Count}" : "";
    public Visibility StepsVisibility => Task?.Steps == null ? Visibility.Collapsed : Visibility.Visible;
    public bool StepsOpen { get; init; }
    public string StepsToolTip => StepsOpen ? "Hide the steps" : "Show the steps";
    public string StepsSpoken => $"{StepsToolTip}, {StepsText.Replace("/", " of ")} done";
    public IReadOnlyList<StepRow> StepRows => StepsOpen && Task is { Steps: { } steps } task
        ? steps.Select((s, i) => new StepRow(task, i, s.Text, s.Done, StepBrush)).ToList() : [];
    public System.Windows.Media.Brush StepBrush { get; init; } = System.Windows.Media.Brushes.Gray;
    public System.Windows.Media.Brush RowBackground { get; init; } = System.Windows.Media.Brushes.Transparent;
    public System.Windows.Media.Brush TitleBrush { get; init; } = System.Windows.Media.Brushes.Gray;
    public System.Windows.Media.Brush DetailBrush { get; init; } = System.Windows.Media.Brushes.Gray;
    public System.Windows.Media.Brush? CalendarDotBrush { get; init; }
    public FontWeight TitleWeight { get; init; } = FontWeights.SemiBold;
    public Visibility CalendarDotVisibility => CalendarDotBrush == null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility DetailVisibility => string.IsNullOrEmpty(Detail) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility JoinVisibility => string.IsNullOrEmpty(JoinUrl) ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>One step under its task.</summary>
public sealed record StepRow(Models.TodoTaskItem Task, int Index, string Text, bool Done, System.Windows.Media.Brush Brush)
{
    public TextDecorationCollection? Decorations => Done ? TextDecorations.Strikethrough : null;
}

public partial class TodayCardView : System.Windows.Controls.UserControl
{
    private CalendarFeedService? _feed;
    private DateTime _month = DateTime.Today;
    private DateTime _selected = DateTime.Today;
    private readonly HashSet<INotifyPropertyChanged> _subscriptions = new();
    private MainViewModel? _owner;
    private Models.TodoTaskItem? _editingTask;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly DispatcherTimer _undoTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    private bool _bulkChange;
    private bool _week;   // the list shows the next 7 days instead of the selected one

    public TodayCardView()
    {
        InitializeComponent();
        Loaded += Start;
        Loaded += (_, _) => UpdateTaskSubmitState();
        Unloaded += Stop;
        MochiDock.Services.ThemeService.RedrawOnThemeChange(this, Render);   // calendar cells copy theme brushes when built
        Loaded += (_, _) => { MochiDock.Core.DateDisplay.Changed -= DateFormatChanged; MochiDock.Core.DateDisplay.Changed += DateFormatChanged; };
        Unloaded += (_, _) => MochiDock.Core.DateDisplay.Changed -= DateFormatChanged;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) Start(this, new RoutedEventArgs());
            else Stop(this, new RoutedEventArgs());
        };
        _timer.Tick += Tick;
        LogPanel.TodayAsked += () => JumpToToday(this, new RoutedEventArgs());
        _undoTimer.Tick += (_, _) => { if (UndoBanner.IsMouseOver || UndoButton.IsKeyboardFocused) return; HideUndo(); };
    }

    private void Start(object s, RoutedEventArgs e)
    {
        Stop(s, e);
        if (!IsVisible) return;
        _owner = DataContext as MainViewModel;
        if (_owner != null)
        {
            _owner.Tasks.CollectionChanged += Changed;
            _owner.PropertyChanged += OwnerPropertyChanged;
            _owner.FastingChanged += Render;
            _owner.DayLogChanged += LogChanged;
            _owner.TodayRequested += ShowCalendarPage;
            _feed = _owner.CalendarFeed;
            if (_feed != null)
            {
                _feed.Changed += FeedChanged;
                _feed.SetVisible(true);   // the feed is only polled while this card is on screen
            }
        }
        _timer.Start();
        Render();
    }

    private void Stop(object s, RoutedEventArgs e)
    {
        _timer.Stop();
        if (_feed != null)
        {
            _feed.Changed -= FeedChanged;
            _feed.SetVisible(false);
            _feed = null;
        }
        if (_owner != null)
        {
            _owner.Tasks.CollectionChanged -= Changed;
            _owner.PropertyChanged -= OwnerPropertyChanged;
            _owner.FastingChanged -= Render;
            _owner.DayLogChanged -= LogChanged;
            _owner.TodayRequested -= ShowCalendarPage;
        }
        foreach (var t in _subscriptions) t.PropertyChanged -= TaskChanged;
        _subscriptions.Clear();
        CancelEdit(rerender: false);
        CloseNote(save: true);   // the dock closed: what was typed is not lost
        CloseSearch(rerender: false);
        HideUndo();
        LogPanel.Close();
        ShowCalendarPage();   // the next time it opens on the calendar
        _owner = null;
    }

    private void Tick(object? s, EventArgs e) => Render();
    private void DateFormatChanged() => Dispatcher.BeginInvoke(() => { if (IsVisible) Render(); });
    private void FeedChanged() => Dispatcher.BeginInvoke(() => { if (IsVisible) Render(); });

    private void JoinMeeting_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string url })
        {
            MochiDock.Services.ShellLauncher.OpenMeetingLink(url);
        }
    }

    private void CalendarStatus_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        OpenCalendarSettingsIfNeeded();
    }

    private void CalendarStatus_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            OpenCalendarSettingsIfNeeded();
            e.Handled = true;
        }
    }

    private void OpenCalendarSettingsIfNeeded()
    {
        if (_feed == null || !_feed.IsConnected || _feed.State == CalendarFeedState.Invalid)
            App.OpenSettings(MochiDock.Core.SettingsSections.Calendar);
    }

    private void TaskInputBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        UpdateTaskSubmitState();
        UpdateTaskPreview();
        UpdateEditBanner();
    }

    // The edit line already names the target day, so the preview is for new tasks.
    private void UpdateTaskPreview()
    {
        string text = _editingTask == null ? TaskRepeatInput.Preview(TaskInputBox.Text, DateTime.Now, _selected) : "";
        TaskPreviewText.Text = text;
        TaskPreviewText.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateTaskSubmitState()
    {
        if (TaskSubmitButton != null)
            TaskSubmitButton.IsEnabled = !string.IsNullOrWhiteSpace(TaskInputBox.Text);
    }
    private void Changed(object? s, NotifyCollectionChangedEventArgs e) { if (!_bulkChange) Render(); }
    private void TaskChanged(object? s, PropertyChangedEventArgs e) => Render();

    private void Previous(object s, RoutedEventArgs e)
    {
        _month = _month.AddMonths(-1);
        Render();
    }

    private void Next(object s, RoutedEventArgs e)
    {
        _month = _month.AddMonths(1);
        Render();
    }

    private void Week_Click(object s, RoutedEventArgs e)
    {
        CloseSearch(rerender: false);
        _week = !_week;
        _month = DateTime.Today;
        _selected = DateTime.Today;   // where a new task without a day goes
        Render();
    }

    private void JumpToToday(object s, RoutedEventArgs e)
    {
        CloseSearch(rerender: false);
        _week = false;
        _month = DateTime.Today;
        _selected = DateTime.Today;
        Render();
    }

    private void OwnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.ShowJapanHolidays) or nameof(MainViewModel.ShowIndonesiaHolidays) or nameof(MainViewModel.PrimaryHolidayCountry) or nameof(MainViewModel.CountJointLeaveAsDayOff) or nameof(MainViewModel.OwnDays) or nameof(MainViewModel.HolidayListDate) or nameof(MainViewModel.WeekStartsOnMonday))
            Dispatcher.BeginInvoke(() => { if (IsVisible) Render(); });
        else if (e.PropertyName is nameof(MainViewModel.CurrentTimeText) or nameof(MainViewModel.SecondClockCity))
            UpdateSecondClock();
        if (e.PropertyName is nameof(MainViewModel.CurrentTimeText) or nameof(MainViewModel.EnableWorldClock) or nameof(MainViewModel.EnableDayLog) or nameof(MainViewModel.WorldClockCities))
            UpdateWorldClock();
    }

    private void UpdateSecondClock() => SecondClockText.Text = SecondClock.Text(_owner?.SecondClockCity, DateTimeOffset.Now);

    // The calendar status shares the row and gives way to the clock.
    private void SecondClock_SizeChanged(object sender, SizeChangedEventArgs e) =>
        CalendarStatusText.Margin = new Thickness(2, 0, e.NewSize.Width > 0 ? e.NewSize.Width + 12 : 2, 6);

    // ---- Tasks (merged from the former Tasks tab) -------------------------------------------------------------------

    private void AddTask_Click(object sender, RoutedEventArgs e) => SubmitTask();

    private void TaskInputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { SubmitTask(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Escape && _editingTask != null) { CancelEdit(); e.Handled = true; }
    }

    // Natural language such as "Review in 30m" or "Gym every Monday 19:00" is parsed by the view model.
    private void SubmitTask()
    {
        string text = TaskInputBox.Text.Trim();
        if (text.Length == 0 || _owner == null) return;
        if (_editingTask != null)
        {
            _owner.EditTask(_editingTask, text, null, _selected);
            CancelEdit();
            return;
        }
        _owner.AddTask(text, null, _selected);
        TaskInputBox.Text = "";
    }

    private void TaskCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AgendaRow { Task: { } task } }) _owner?.ToggleTask(task);
        else if (sender is System.Windows.Controls.CheckBox { DataContext: AgendaRow { FastDate: { } day } } box)
            _owner?.SetFasted(day, box.IsChecked == true);
    }

    private void CancelEdit_Click(object sender, RoutedEventArgs e) => CancelEdit();

    // The single "..." button on a task row opens the same menu as a right-click: Edit, Snooze, Mark done, Delete.
    private void TaskMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AgendaRow { Task: { } task } } button)
            OpenTaskContextMenu(button, task, System.Windows.Controls.Primitives.PlacementMode.Bottom);
    }

    private void AgendaRow_LeftClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_search && sender is FrameworkElement { DataContext: AgendaRow found } foundRow)
        {
            if (!ClickedButton(e.OriginalSource, foundRow)) { GoToDay(found.Day); e.Handled = true; }
            return;
        }
        if (e.ClickCount != 2 || sender is not FrameworkElement { DataContext: AgendaRow { Task: { } task } } row) return;
        if (ClickedButton(e.OriginalSource, row)) return;
        BeginEditTask(task);
        e.Handled = true;
    }

    private static bool ClickedButton(object source, DependencyObject row)
    {
        for (DependencyObject? cur = source as DependencyObject; cur != null && !ReferenceEquals(cur, row); cur = VisualTreeHelper.GetParent(cur))
            if (cur is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    private void AgendaRow_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space)) return;
        if (e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.CheckBox) return;
        if (_search && sender is FrameworkElement { DataContext: AgendaRow found })
        {
            GoToDay(found.Day);
            e.Handled = true;
        }
        else if (sender is FrameworkElement { DataContext: AgendaRow { Task: { } task } })
        {
            BeginEditTask(task);
            e.Handled = true;
        }
    }

    private void BeginEditTask(Models.TodoTaskItem task)
    {
        CloseNote(save: true);
        if (_search)
        {
            CloseSearch(rerender: false);
            _selected = task.DueTime?.Date ?? DateTime.Today;
            _month = _selected;
        }
        _editingTask = task;
        if (_week) _selected = task.DueTime is { } due && due.Date > DateTime.Today ? due.Date : DateTime.Today;
        HideUndo();
        if (_owner != null) _owner.IsEditingInDock = true;
        TaskInputBox.Text = TaskRepeatInput.FormatForEdit(task.Title, task.DueTime, task.AllDay, task.IsCompleted ? null : task.Repeat);
        TaskSubmitButton.Content = "Save";
        EditBanner.Visibility = Visibility.Visible;
        UpdateEditBanner();
        Render();
        TaskInputBox.Focus();
        TaskInputBox.SelectAll();
    }

    private void DeleteTask(Models.TodoTaskItem task)
    {
        if (_owner == null) return;
        if (ReferenceEquals(task, _editingTask)) CancelEdit(rerender: false);
        if (ReferenceEquals(task, _noteTask)) CloseNote(save: true);   // Undo brings the task back with it
        _owner.DeleteTask(task);
        ShowUndo($"Deleted \u201C{task.Title}\u201D");
    }

    private void ClearFinishedTasks()
    {
        if (_owner is not { } owner) return;
        int count = 0;
        ChangeMany(() => count = owner.ClearFinishedTasks());
        if (count > 0) ShowUndo(count == 1 ? "Cleared 1 finished task" : $"Cleared {count} finished tasks");
    }

    // Many tasks at once: draw the card once at the end, not after each of them.
    private void ChangeMany(Action change)
    {
        _bulkChange = true;
        try { change(); }
        finally { _bulkChange = false; }
        Render();
    }

    private void ShowUndo(string text)
    {
        UndoBannerText.Text = text;
        UndoBanner.Visibility = Visibility.Visible;
        _undoTimer.Stop();
        _undoTimer.Start();
    }

    private void HideUndo()
    {
        _undoTimer.Stop();
        UndoBanner.Visibility = Visibility.Collapsed;
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        HideUndo();
        if (_owner is { } owner) ChangeMany(owner.UndoTaskRemoval);
    }

    // Reading the line keeps it; it gets its full time again once the pointer leaves.
    private void UndoBanner_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_undoTimer.IsEnabled) return;
        _undoTimer.Stop();
        _undoTimer.Start();
    }

    private void UpdateEditBanner()
    {
        if (_editingTask == null) return;
        // A day typed into the text wins over the selected one, unless the title already had it.
        var named = TaskDateInput.Extract(_editingTask.Title, DateTime.Today).Day is null ? TaskDateInput.Extract(TaskRepeatInput.Extract(TaskInputBox.Text, _selected).Text, DateTime.Today).Day : null;
        var day = named ?? _selected.Date;
        string target = MochiDock.Core.DateDisplay.Short(day);
        EditBannerText.Text = _editingTask.DueTime is { } due && due.Date != day
            ? $"Editing · moving to {target}"
            : $"Editing · {target} (click a day to move)";
    }

    private void CancelEdit(bool rerender = true)
    {
        if (_owner != null) _owner.IsEditingInDock = false;
        if (_editingTask == null && EditBanner.Visibility != Visibility.Visible) return;
        _editingTask = null;
        TaskSubmitButton.Content = "+ Add";
        EditBanner.Visibility = Visibility.Collapsed;
        TaskInputBox.Text = "";
        if (_week) _selected = DateTime.Today;
        if (rerender) Render();
    }

    private void Render()
    {
        if (_editingTask != null && (_owner == null || !_owner.Tasks.Contains(_editingTask)))
            CancelEdit(rerender: false);
        if (_noteTask != null && _owner?.Tasks.Contains(_noteTask) != true) CloseNote(save: false);
        UpdateEditBanner();
        UpdateTaskPreview();
        UpdateSecondClock();
        UpdateWorldClock();
        if (_owner != null)
        {
            var current = _owner.Tasks.Cast<INotifyPropertyChanged>().ToHashSet();
            foreach (var t in _subscriptions.Where(t => !current.Contains(t)).ToArray())
            {
                t.PropertyChanged -= TaskChanged;
                _subscriptions.Remove(t);
            }
            foreach (var t in current)
            {
                if (_subscriptions.Add(t)) t.PropertyChanged += TaskChanged;
            }
        }

        bool enableJp = _owner?.ShowJapanHolidays ?? true;
        bool enableId = _owner?.ShowIndonesiaHolidays ?? true;
        string primaryCountry = _owner?.PrimaryHolidayCountry ?? "both";
        bool countJointLeave = _owner?.CountJointLeaveAsDayOff ?? false;

        // Month header and selected day in the chosen date format (Settings > General).
        MonthLabel.Text = MochiDock.Core.DateDisplay.Month(_month);

        // Selected Date Header: yyyy/MM/dd ddd (e.g. 2026/11/05 木)
        SelectedLabel.Text = _week ? "Next 7 days" : MochiDock.Core.DateDisplay.Full(_selected);
        WeekIcon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, _week ? "IslandAccentBrush" : "IslandMutedInkBrush");
        System.Windows.Automation.AutomationProperties.SetHelpText(WeekButton, _week ? "On" : "Off");

        SelectedLabel.Visibility = _search ? Visibility.Collapsed : Visibility.Visible;
        SearchBox.Visibility = _search ? Visibility.Visible : Visibility.Collapsed;
        HolidayBanner.Visibility = _search ? Visibility.Hidden : Visibility.Visible;   // about the selected day, not the results
        SearchIcon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, _search ? "IslandAccentBrush" : "IslandMutedInkBrush");

        // Fixed-Height Holiday Status
        var selectedHolidays = HolidayEngine.OrderByPrimary(
            HolidayEngine.GetHolidays(_selected, enableJp, enableId),
            enableJp, enableId, primaryCountry);
        var selectedMine = MyDays.On(_selected);
        if (selectedHolidays.Count > 0 || selectedMine != null)
        {
            HolidayBanner.Opacity = 1.0;
            HolidayLabel.Fill(HolidayBannerText, selectedHolidays, onePerLine: false);
            if (selectedMine is { } selectedDay) HolidayLabel.Prepend(HolidayBannerText, selectedDay.Text);
        }
        else if (HolidayEngine.MissingText(_selected.Year, enableJp, enableId) is { Length: > 0 } missing)
        {
            // Past the last announced year an empty day would look like "no holiday".
            HolidayBanner.Opacity = 1.0;
            HolidayBannerText.Text = missing;
        }
        else
        {
            // Keep banner space reserved with invisible/subtle opacity to guarantee no layout displacement
            HolidayBanner.Opacity = 0.0;
            HolidayBannerText.Inlines.Clear();
        }

        bool restoreDayFocus = DaysPanel.IsKeyboardFocusWithin;
        System.Windows.Controls.Button? selectedBtn = null;
        DaysPanel.Children.Clear();
        var allEvents = _feed?.Events ?? Array.Empty<AgendaEvent>();
        var cardTasks = (_owner?.Tasks ?? Enumerable.Empty<Models.TodoTaskItem>())
            .Select(t => new ScheduleCardTask(t.Title, t.DueTime, t.AllDay, t.IsCompleted, DoneAt: t.DoneAt)).ToList();
        var firstDay = _owner?.WeekStartsOnMonday == true ? DayOfWeek.Monday : DayOfWeek.Sunday;
        var monthDays = LocalCalendar.Days(_month, firstDay).ToList();
        var dayColors = monthDays.Count > 0 ? AgendaLogic.DayEventColors(allEvents, monthDays[0], monthDays[^1].AddDays(1)) : new Dictionary<DateTime, List<string>>();
        var taskDays = monthDays.Count > 0 && _owner != null
            ? AgendaLogic.DaysWithTasks(_owner.Tasks.Select(t => (t.DueTime, t.IsCompleted)), monthDays[0], monthDays[^1].AddDays(1), DateTime.Today)
            : new HashSet<DateTime>();
        // Later occurrences of repeating tasks: not tasks yet, so a fainter dot, and listed in the day's hover card.
        var upcomingDays = new HashSet<DateTime>();
        if (monthDays.Count > 0)
            foreach (var (task, at) in UpcomingTasks(monthDays[0], monthDays[^1].AddDays(1)).ToList())
            {
                upcomingDays.Add(at.Date);
                cardTasks.Add(new ScheduleCardTask(task.Title, at, task.Repeat!.AllDay, false));
            }

        // On the Log page the dots are about the log, not about what is planned.
        var logDays = IsLogPage ? _owner?.DaysInLog() ?? new() : null;

        // 1. Weekday Headers, starting on the configured first day
        var weekdayLabels = new[] { "Su", "Mo", "Tu", "We", "Th", "Fr", "Sa" }; // indexed by DayOfWeek
        for (int i = 0; i < weekdayLabels.Length; i++)
        {
            var weekday = (DayOfWeek)(((int)firstDay + i) % 7);
            var text = new TextBlock
            {
                Text = weekdayLabels[(int)weekday],
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            };

            if (weekday == DayOfWeek.Saturday)
            {
                text.SetResourceReference(TextBlock.ForegroundProperty, "IslandSaturdayBrush");
            }
            else if (weekday == DayOfWeek.Sunday)
            {
                text.SetResourceReference(TextBlock.ForegroundProperty, "IslandNegativeBrush");
            }
            else
            {
                text.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
            }

            DaysPanel.Children.Add(text);
        }

        // 2. 42 calendar days from the configured first day
        foreach (var day in monthDays)
        {
            dayColors.TryGetValue(day.Date, out var eventDotColors);
            bool hasEvent = eventDotColors is { Count: > 0 };
            bool hasTask = taskDays.Contains(day.Date);
            bool hasUpcoming = !hasTask && upcomingDays.Contains(day.Date);
            var holidays = HolidayEngine.OrderByPrimary(
                HolidayEngine.GetHolidays(day, enableJp, enableId),
                enableJp, enableId, primaryCountry);
            bool isHoliday = holidays.Count > 0;
            // Joint leave of the user's own country: softer than a holiday, because not every employer gives it.
            bool isJointLeave = !countJointLeave && holidays.Any(h => h.IsJointLeave && HolidayEngine.IsPrimaryHoliday(h, enableJp, enableId, primaryCountry));
            bool isPrimaryHoliday = holidays.Any(h => (countJointLeave || !h.IsJointLeave) && HolidayEngine.IsPrimaryHoliday(h, enableJp, enableId, primaryCountry));
            bool isSecondaryHoliday = holidays.Any(h => !HolidayEngine.IsPrimaryHoliday(h, enableJp, enableId, primaryCountry));
            // The user's own day decides over the lists and the weekend. A public holiday worked keeps the dot of a holiday elsewhere.
            var mine = MyDays.On(day);
            if (mine is { } own)
            {
                isSecondaryHoliday |= !own.IsOff && isPrimaryHoliday;
                isPrimaryHoliday = own.IsOff;
                isJointLeave = own.Status == MyDayStatus.LeaveRecommended;
            }
            bool isOwnWorkday = mine is { IsOff: false };
            bool isSunday = day.DayOfWeek == DayOfWeek.Sunday;
            bool isSaturday = day.DayOfWeek == DayOfWeek.Saturday;
            bool isCurrentMonth = day.Month == _month.Month;
            bool isToday = day.Date == DateTime.Today;
            bool isSelected = day.Date == _selected.Date;

            // Day Container Grid
            // Fills the UniformGrid slot (no fixed size) so the highlight can never exceed its cell.
            var dayGrid = new Grid
            {
                Margin = new Thickness(2),
                SnapsToDevicePixels = true,
                UseLayoutRounding = true
            };

            // Selected & Today Selection Border
            var highlightBorder = new Border
            {
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(isSelected || isToday ? 1.5 : 0),
                Background = isSelected
                    ? (System.Windows.Media.Brush)FindResource("IslandChipActiveBrush")
                    : (isToday ? (System.Windows.Media.Brush)FindResource("IslandChipBackgroundBrush") : System.Windows.Media.Brushes.Transparent)
            };

            if (isSelected)
            {
                highlightBorder.SetResourceReference(Border.BorderBrushProperty, "IslandAccentBrush");
            }
            else if (isToday)
            {
                highlightBorder.SetResourceReference(Border.BorderBrushProperty, "IslandPositiveBrush");
            }
            // Behind the selection border: the Ramadan tint, only while the fasting tracker is on.
            int? fastingOffset = _owner is { EnableFastingTracker: true } ? _owner.Fasting.Data.RamadanStartOffsetDays : null;
            bool isRamadan = fastingOffset is { } ramadanOffset && MochiDock.Core.FastingPolicy.IsRamadan(day, ramadanOffset);
            if (isRamadan) dayGrid.Children.Add(RamadanTint(isCurrentMonth));
            dayGrid.Children.Add(highlightBorder);

            // Day Number Text
            var dayText = new TextBlock
            {
                Text = day.Day.ToString(),
                FontSize = 12,
                FontWeight = (isToday || isPrimaryHoliday) ? FontWeights.Bold : FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                // Same lift on every cell so numbers share one baseline; dots sit below it in the freed space.
                Margin = new Thickness(0, 0, 0, 5),
                Opacity = isCurrentMonth ? 1.0 : 0.35
            };

            // Color: Red for Sunday & primary (local day-off) Holidays, Blue for Saturday, else InkBrush.
            // Secondary (reference) holidays keep the normal weekday color so they aren't confused with days off.
            if ((isSunday && !isOwnWorkday) || isPrimaryHoliday)
            {
                dayText.SetResourceReference(TextBlock.ForegroundProperty, "IslandNegativeBrush");
            }
            else if (isJointLeave)
            {
                dayText.SetResourceReference(TextBlock.ForegroundProperty, "IslandOrangeBrush");
            }
            else if (isSaturday && !isOwnWorkday)
            {
                dayText.SetResourceReference(TextBlock.ForegroundProperty, "IslandSaturdayBrush");
            }
            else
            {
                dayText.SetResourceReference(TextBlock.ForegroundProperty, "IslandInkBrush");
            }
            dayGrid.Children.Add(dayText);

            var qadhaStatus = _owner?.GetQadhaStatus(day);
            bool inLog = logDays?.Contains(day.Date) == true;
            if (inLog)
            {
                var dot = new System.Windows.Shapes.Ellipse
                {
                    Width = 4, Height = 4, Opacity = isCurrentMonth ? 1.0 : 0.5, Margin = new Thickness(0, 0, 0, 3),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom
                };
                dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "IslandAccentBrush");
                dayGrid.Children.Add(dot);
            }
            else if (logDays == null && ((isHoliday || mine != null) && isCurrentMonth || hasEvent || hasTask || hasUpcoming))
            {
                var dotsPanel = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 3)
                };

                void AddDot(string brushKey, double opacity = 1.0)
                {
                    var dot = new System.Windows.Shapes.Ellipse
                    {
                        Width = 4,
                        Height = 4,
                        Margin = new Thickness(dotsPanel.Children.Count > 0 ? 3 : 0, 0, 0, 0),
                        Opacity = opacity
                    };
                    dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, brushKey);
                    dotsPanel.Children.Add(dot);
                }

                if (isPrimaryHoliday && isCurrentMonth)
                    AddDot("IslandNegativeBrush");

                if ((isSecondaryHoliday || isJointLeave) && isCurrentMonth)
                    AddDot("IslandOrangeBrush", 0.85);

                if (mine?.Status == MyDayStatus.Work && isCurrentMonth)
                    AddDot("IslandSecondaryInkBrush");

                if (eventDotColors != null)
                {
                    foreach (string colorKey in eventDotColors)
                        AddDot(CalendarFeedPolicy.BrushKey(colorKey), isCurrentMonth ? 1.0 : 0.5);
                }

                if (hasTask)
                    AddDot("IslandAccentBrush", isCurrentMonth ? 1.0 : 0.5);
                else if (hasUpcoming)
                    AddDot("IslandAccentBrush", isCurrentMonth ? 0.45 : 0.25);

                dayGrid.Children.Add(dotsPanel);
            }

            // Fasting mark in the corner, apart from the event dots, so the whole plan shows at a glance.
            var dayStatus = isRamadan ? _owner?.GetRamadanStatus(day) : qadhaStatus;
            if (MochiDock.Core.FastingPolicy.CalendarMark(dayStatus) is { } mark)
                dayGrid.Children.Add(FastingMark(mark.Filled, mark.BrushKey, isCurrentMonth));

            // Clickable Transparent Button Overlay
            var btn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("DayCellButtonStyle"),
                Content = dayGrid
            };
            var dayNotes = new List<string>();
            if (mine is { } mineNote) dayNotes.Add(mineNote.Text);
            dayNotes.AddRange(holidays.Select(HolidayLabel.Name));
            if (fastingOffset is { } eidOffset)
            {
                var note = MochiDock.Core.FastingPolicy.EidName(day, eidOffset)
                    ?? (isRamadan ? (dayStatus != null ? $"Ramadan · {dayStatus}" : "Ramadan") : null);
                if (note != null)
                {
                    dayNotes.Add(note);
                    System.Windows.Automation.AutomationProperties.SetHelpText(btn, note);
                }
            }
            System.Windows.Automation.AutomationProperties.SetName(btn,
                AgendaLogic.FormatDayAutomationName(day, isToday, isSelected, holidays.Count(h => countJointLeave || !h.IsJointLeave), eventDotColors?.Count ?? 0, hasTask, holidays.Any(h => h.IsJointLeave), hasUpcoming) + (mine is { } said ? ", " + said.Text : "") + (inLog ? ", in the log" : ""));
            if (isSelected) selectedBtn = btn;

            if (qadhaStatus != null && _owner != null)
            {
                string byHand = _owner.IsFastPlannedByHand(day) ? " by you" : "";
                string fasting = $"Qadha fast · {qadhaStatus}{byHand}{FastLengthSuffix(day)}";
                dayNotes.Add(fasting);
                System.Windows.Automation.AutomationProperties.SetHelpText(btn, fasting);
            }

            // Hover card: the day's notes (own day, holiday, fasting) plus its schedule, so another day can be checked without selecting it.
            var dayCard = ScheduleCards.ForDay(day, allEvents, cardTasks, DateTime.Now, dayNotes);
            btn.ToolTip = dayCard.IsEmpty ? null : ScheduleCardViews.BuildDay(dayCard);

            var capturedDay = day;
            btn.Click += (_, _) =>
            {
                CloseSearch(rerender: false);
                _week = false;
                _selected = capturedDay;
                Render();
            };
            btn.MouseRightButtonUp += (sender, args) =>
            {
                if (_owner == null) return;
                CloseSearch(rerender: false);
                _week = false;
                _selected = capturedDay;
                var owner = _owner;
                Render();
                var cell = DaysPanel.Children.OfType<System.Windows.Controls.Button>().FirstOrDefault(c => Equals(c.Tag, capturedDay));
                if (cell != null) args.Handled = FastingMenu.Open(cell, owner, capturedDay, menu => AddMyDayItems(menu, owner, capturedDay));
            };
            btn.Tag = capturedDay;

            DaysPanel.Children.Add(btn);
        }

        if (restoreDayFocus) selectedBtn?.Focus();

        RenderAgenda(allEvents);
        RenderLog();
    }

    private IEnumerable<(Models.TodoTaskItem Task, DateTime At)> UpcomingTasks(DateTime from, DateTime to) =>
        (_owner?.Tasks ?? Enumerable.Empty<Models.TodoTaskItem>()).Where(t => !t.IsCompleted && t.Repeat != null)
            .SelectMany(t => t.Repeat!.Upcoming(from, to, DateTime.Today).Select(at => (t, at)));

    // One day's agenda: calendar events (all-day first) merged with tasks due that day, ordered by time.
    private List<AgendaRow> RowsFor(DateTime shown, IReadOnlyList<AgendaEvent> allEvents)
    {
        var events = AgendaLogic.ForDay(allEvents, shown);
        var focus = shown.Date == DateTime.Today ? AgendaLogic.Focus(events, DateTime.Now) : null;
        System.Windows.Media.Brush Brush(string key) => (System.Windows.Media.Brush)FindResource(key);
        bool showCalendarLabels = (_feed?.Feeds.Count ?? 0) > 1;
        var rules = _owner?.GetCalendarActivityRules();

        var timed = new List<(DateTime Sort, int Group, AgendaRow Row)>();
        foreach (var e in events) timed.Add((e.AllDay ? e.Start.Date : e.Start, e.AllDay ? 0 : 1, EventRow(e)));

        AgendaRow EventRow(AgendaEvent e)
        {
            bool isFocus = focus != null && ReferenceEquals(focus.Event, e);
            string detail = CalendarFeedPolicy.FormatDetail(e.CalendarName, showCalendarLabels, isFocus ? focus!.Text : null, e.Place);
            string hint = "";
            if (!e.AllDay)
            {
                var activity = AgendaLogic.ClassifyActivity(e, rules);
                hint = $"Mascot badge: {ActivityLabel(activity)} · Right-click to change";
            }
            var tip = ScheduleCardViews.Build(ScheduleCards.ForEvent(e, DateTime.Now, showCalendarLabels, hint));
            return new AgendaRow
            {
                TimeText = AgendaLogic.TimeText(e),
                Title = e.Title,
                Detail = detail,
                RowToolTip = tip,
                Event = e,
                JoinUrl = e.JoinUrl,
                CalendarDotBrush = showCalendarLabels ? Brush(CalendarFeedPolicy.BrushKey(e.CalendarColor)) : null,
                TitleBrush = isFocus ? Brush("IslandAccentBrush") : Brush("IslandInkBrush"),
                DetailBrush = isFocus ? Brush("IslandAccentBrush") : Brush("IslandMutedInkBrush"),
                TitleWeight = isFocus ? (FontWeight)FindResource("IslandHeadingWeight") : (FontWeight)FindResource("IslandSmallLabelWeight")
            };
        }
        foreach (var t in _owner?.Tasks ?? Enumerable.Empty<Models.TodoTaskItem>())
        {
            var group = AgendaLogic.TaskGroup(t.DueTime, t.IsCompleted, shown, DateTime.Today, t.DoneAt);
            if (group == AgendaTaskGroup.None) continue;
            string countdown = t.CountdownText;
            string timeText = t.DueTime is { } due
                ? (t.AllDay
                    ? (group == AgendaTaskGroup.OnDay ? "All day" : MochiDock.Core.DateDisplay.Short(due))
                    : (group == AgendaTaskGroup.OnDay ? due.ToString("HH:mm") : MochiDock.Core.DateDisplay.Short(due) + due.ToString(" HH:mm")))
                : "—";
            bool floatingOverdue = group == AgendaTaskGroup.Floating && t.DueTime != null && (!t.AllDay || t.DueTime.Value.Date < DateTime.Today);
            var row = new AgendaRow
            {
                TimeText = timeText,
                Title = t.Title,
                Detail = (string.IsNullOrEmpty(countdown) ? (floatingOverdue ? "Task · overdue" : "Task") : "Task · " + countdown)
                    + (t.RepeatText.Length > 0 ? " · " + t.RepeatText : "")
                    + (t.FocusMinutes > 0 ? $" · {ScheduleCards.Span(TimeSpan.FromMinutes(t.FocusMinutes))} focus" : ""),
                RowToolTip = ScheduleCardViews.Build(ScheduleCards.ForTask(
                    new ScheduleCardTask(t.Title, t.DueTime, t.AllDay, t.IsCompleted, t.RepeatText, t.Note ?? "", t.FocusMinutes, Steps: t.Steps?.Count ?? 0, StepsDone: t.Steps?.Count(s => s.Done) ?? 0), DateTime.Now,
                    "Double-click to edit · Right-click or ⋯ for actions")),
                Task = t,
                StepsOpen = _openSteps.Contains(t.Id),
                StepBrush = Brush("IslandSecondaryInkBrush"),
                RowBackground = ReferenceEquals(t, _editingTask) ? Brush("IslandChipActiveBrush") : System.Windows.Media.Brushes.Transparent,
                TitleBrush = Brush(t.IsCompleted ? "IslandMutedInkBrush" : "IslandInkBrush"),
                DetailBrush = Brush((t.IsDueSoon || t.IsOverdue) && !t.IsCompleted ? "IslandRedBrush" : "IslandMutedInkBrush"),
                TitleWeight = (FontWeight)FindResource("IslandSmallLabelWeight")
            };
            // All-day tasks on the selected day sit at the top with all-day events; open tasks without a time come later, then what was finished that day.
            int rowGroup = group == AgendaTaskGroup.Finished ? 3 : group == AgendaTaskGroup.Floating ? 2 : (t.AllDay ? 0 : 1);
            timed.Add((t.DueTime ?? DateTime.MaxValue, rowGroup, row));
        }

        // What a faint dot stands for. No checkbox or menu: it becomes a task when the one before it is done or skipped.
        foreach (var (task, at) in UpcomingTasks(shown.Date, shown.Date.AddDays(1)))
            timed.Add((at, task.Repeat!.AllDay ? 0 : 1, new AgendaRow
            {
                TimeText = task.Repeat.AllDay ? "All day" : at.ToString("HH:mm"),
                Title = task.Title,
                Detail = "Later · " + task.RepeatText,
                RowToolTip = "Comes up after the one before it is done or skipped",
                TitleBrush = Brush("IslandMutedInkBrush"),
                DetailBrush = Brush("IslandMutedInkBrush"),
                TitleWeight = (FontWeight)FindResource("IslandSmallLabelWeight")
            }));

        if (_owner != null && QadhaRow(_owner, shown) is { } qadha)
            timed.Add((shown.Date, 0, qadha));

        var rows = timed.OrderBy(x => x.Group).ThenBy(x => x.Sort).Select(x => x.Row).ToList();
        foreach (var row in rows) row.Day = shown.Date;
        return rows;
    }

    // Days without anything are left out.
    private List<AgendaRow> WeekRows(IReadOnlyList<AgendaEvent> allEvents)
    {
        var rows = new List<AgendaRow>();
        for (int i = 0; i < 7; i++)
        {
            var day = DateTime.Today.AddDays(i);
            var dayRows = RowsFor(day, allEvents);
            if (dayRows.Count == 0) continue;
            string name = i == 0 ? "TODAY" : i == 1 ? "TOMORROW" : day.ToString("dddd", CultureInfo.InvariantCulture).ToUpperInvariant();
            dayRows[0].DayHeader = $"{name} · {MochiDock.Core.DateDisplay.Short(day)}";
            rows.AddRange(dayRows);
        }
        return rows;
    }

    private void RenderAgenda(IReadOnlyList<AgendaEvent> allEvents)
    {
        var rows = _search ? SearchRows(allEvents) : _week ? WeekRows(allEvents) : RowsFor(_selected, allEvents);
        AgendaEmptyText.Text = _search ? (string.IsNullOrWhiteSpace(SearchBox.Text) ? "Type a word from a task, its note or an event" : "Nothing found")
            : _week ? "Nothing in the next 7 days" : "Nothing scheduled";
        TaskList.ItemsSource = rows;
        AgendaEmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (_feed == null || !_feed.IsConnected)
        {
            CalendarStatusText.Text = "Connect Google Calendar in Settings";
            CalendarStatusText.Cursor = System.Windows.Input.Cursors.Hand;
            CalendarStatusText.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
        }
        else
        {
            CalendarStatusText.Text = _feed.StatusText;
            CalendarStatusText.Cursor = _feed.State == CalendarFeedState.Invalid ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
            CalendarStatusText.SetResourceReference(TextBlock.ForegroundProperty, _feed.State == CalendarFeedState.Invalid ? "IslandNegativeBrush" : "IslandMutedInkBrush");
        }
    }

    private static Border RamadanTint(bool isCurrentMonth)
    {
        var tint = new Border { CornerRadius = new CornerRadius(7), Opacity = isCurrentMonth ? 1.0 : 0.4, IsHitTestVisible = false };
        tint.SetResourceReference(Border.BackgroundProperty, MochiDock.Core.FastingPolicy.RamadanTintBrushKey);
        return tint;
    }

    // Drawn shapes, not font glyphs, so the mark stays smooth at this size: a ring when planned, a ticked disc when done.
    private static FrameworkElement FastingMark(bool done, string brushKey, bool isCurrentMonth)
    {
        var mark = new Grid
        {
            Width = 9,
            Height = 9,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 2, 0),
            Opacity = isCurrentMonth ? 1.0 : 0.5,
            UseLayoutRounding = false,
            SnapsToDevicePixels = false,
            IsHitTestVisible = false
        };
        var circle = new System.Windows.Shapes.Ellipse();
        circle.SetResourceReference(done ? System.Windows.Shapes.Shape.FillProperty : System.Windows.Shapes.Shape.StrokeProperty, brushKey);
        if (!done) circle.StrokeThickness = 1.6;
        mark.Children.Add(circle);
        if (done)
        {
            var tick = new System.Windows.Shapes.Path
            {
                Data = System.Windows.Media.Geometry.Parse("M2.2,4.7 L3.9,6.4 L6.9,2.9"),
                StrokeThickness = 1.3,
                StrokeStartLineCap = System.Windows.Media.PenLineCap.Round,
                StrokeEndLineCap = System.Windows.Media.PenLineCap.Round,
                StrokeLineJoin = System.Windows.Media.PenLineJoin.Round
            };
            tick.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "IslandGroundBrush");
            mark.Children.Add(tick);
        }
        return mark;
    }

    private string FastLengthSuffix(DateTime date) =>
        _owner?.GetFastDurationForDate(date) is { } length && length > TimeSpan.Zero
            ? $" · {(int)length.TotalHours}h {length.Minutes:00}m" : "";

    // The agenda's fasting line: only for a planned or done day, or one of the suggested good days.
    private AgendaRow? QadhaRow(MainViewModel owner, DateTime shown)
    {
        if (!owner.EnableFastingTracker) return null;
        var status = owner.GetQadhaStatus(shown);
        var suggestion = status == null && !_week && owner.GetQadhaSummary().Remaining > 0
            ? owner.GetFastingSuggestions().FirstOrDefault(s => s.Date == shown.Date) : null;
        if (status == null && suggestion == null) return null;

        System.Windows.Media.Brush Brush(string key) => (System.Windows.Media.Brush)FindResource(key);
        bool done = status == MochiDock.Core.FastingPolicy.StatusDone;
        string detail = suggestion != null ? suggestion.Tags + FastLengthSuffix(shown)
            : owner.GetQadhaFastText(shown) ?? (done ? "Done" : "Planned") + FastLengthSuffix(shown);
        return new AgendaRow
        {
            TimeText = "Fasting",
            FastDate = suggestion == null ? shown.Date : null,
            FastDone = done,
            Title = suggestion != null ? "Good day for qadha" : "Qadha fast",
            Detail = detail,
            RowToolTip = suggestion != null ? "Right-click to plan"
                : (owner.IsFastPlannedByHand(shown) ? "Planned by you" : "Planned") + FastLengthSuffix(shown) + " · Tick when you have fasted · Right-click for options",
            TitleBrush = Brush(suggestion != null || done ? "IslandMutedInkBrush" : "IslandInkBrush"),
            DetailBrush = Brush("IslandMutedInkBrush"),
            TitleWeight = (FontWeight)FindResource("IslandSmallLabelWeight")
        };
    }

    private static string ActivityLabel(CalendarActivityKind kind) => kind switch
    {
        CalendarActivityKind.Working => "Working",
        CalendarActivityKind.Meeting => "Meeting",
        CalendarActivityKind.Eating => "Eating / Lunch",
        CalendarActivityKind.Workout => "Gym / Workout",
        _ => "None",
    };

    private void AgendaRow_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || _owner == null) return;

        if (element.DataContext is AgendaRow { TimeText: "Fasting" })
        {
            e.Handled = FastingMenu.Open(element, _owner, ((AgendaRow)element.DataContext).Day);
            return;
        }

        if (element.DataContext is AgendaRow { Task: { } task })
        {
            e.Handled = true;
            OpenTaskContextMenu(element, task);
            return;
        }

        if (element.DataContext is not AgendaRow { Event: { AllDay: false } ev })
            return;

        e.Handled = true;
        var itemStyle = (Style)FindResource("ModernTrayMenuItemStyle");
        var sepStyle = (Style)FindResource("ModernTraySeparatorStyle");
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("ModernTrayMenuStyle"),
            PlacementTarget = element,
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
        };

        string titleText = (ev.Title ?? "").Trim();
        string shortTitle = titleText.Length > 26 ? titleText[..25] + "…" : titleText;
        menu.Items.Add(new MenuItem { Header = $"Badge for \"{shortTitle}\"", IsEnabled = false, Style = itemStyle });

        var autoKind = AgendaLogic.ClassifyActivity(ev);
        var currentTitleRule = _owner.GetCalendarTitleActivityOverride(ev.Title);
        PopulateActivityMenu(menu.Items, itemStyle, $"Auto ({ActivityLabel(autoKind)})", currentTitleRule, kind =>
        {
            _owner.SetCalendarTitleActivity(ev.Title, kind);
            Render();
        });

        if (!string.IsNullOrWhiteSpace(ev.CalendarName))
        {
            menu.Items.Add(new Separator { Style = sepStyle });
            var calSubmenu = new MenuItem { Header = $"Default for \"{ev.CalendarName}\" calendar", Style = itemStyle };
            var currentCalRule = _owner.GetCalendarFeedActivityOverride(ev.CalendarName);
            PopulateActivityMenu(calSubmenu.Items, itemStyle, "Auto", currentCalRule, kind =>
            {
                _owner.SetCalendarFeedActivity(ev.CalendarName, kind);
                Render();
            });
            menu.Items.Add(calSubmenu);
        }

        menu.IsOpen = true;
    }

    private static void PopulateActivityMenu(ItemCollection items, Style itemStyle, string autoLabel, CalendarActivityKind? current, Action<CalendarActivityKind?> onSelect)
    {
        var choices = new (string Label, CalendarActivityKind? Kind)[]
        {
            (autoLabel, null),
            ("Working", CalendarActivityKind.Working),
            ("Meeting", CalendarActivityKind.Meeting),
            ("Eating / Lunch", CalendarActivityKind.Eating),
            ("Gym / Workout", CalendarActivityKind.Workout),
            ("None (no badge)", CalendarActivityKind.None),
        };
        foreach (var (label, kind) in choices)
        {
            var item = new MenuItem { Header = label, IsChecked = current == kind, Style = itemStyle };
            var selected = kind;
            item.Click += (_, _) => onSelect(selected);
            items.Add(item);
        }
    }

    private void OpenTaskContextMenu(FrameworkElement element, Models.TodoTaskItem task,
        System.Windows.Controls.Primitives.PlacementMode placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint)
    {
        var itemStyle = (Style)FindResource("ModernTrayMenuItemStyle");
        var sepStyle = (Style)FindResource("ModernTraySeparatorStyle");
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("ModernTrayMenuStyle"),
            PlacementTarget = element,
            Placement = placement,
        };

        var editItem = new MenuItem { Header = "Edit task", Style = itemStyle };
        editItem.Click += (_, _) => BeginEditTask(task);
        menu.Items.Add(editItem);
        AddNoteItems(menu.Items, itemStyle, task);
        var stepsItem = new MenuItem { Header = task.Steps == null ? "Add steps" : "Edit steps", Style = itemStyle };
        stepsItem.Click += (_, _) => OpenSteps(task);
        menu.Items.Add(stepsItem);
        if (!task.IsCompleted && _owner != null)
        {
            var focusItem = new MenuItem { Header = $"Focus on this ({_owner.FocusMinutes} min)", Style = itemStyle };
            focusItem.Click += (_, _) => _owner?.FocusOnTask(task);
            menu.Items.Add(focusItem);
        }

        if (!task.IsCompleted)
        {
            var snoozeSub = new MenuItem { Header = "Snooze", Style = itemStyle };
            PopulateSnoozeMenu(snoozeSub.Items, itemStyle, sepStyle, task);
            menu.Items.Add(snoozeSub);

            var repeatSub = new MenuItem { Header = "Repeat", Style = itemStyle };
            PopulateRepeatMenu(repeatSub.Items, itemStyle, task);
            menu.Items.Add(repeatSub);

            if (task.Repeat?.ParsedRule() is { } rule)
            {
                var endSub = new MenuItem { Header = "Repeat ends", Style = itemStyle };
                PopulateRepeatEndMenu(endSub.Items, itemStyle, task, rule);
                menu.Items.Add(endSub);
            }
        }

        var toggleItem = new MenuItem { Header = task.IsCompleted ? "Mark undone" : "Mark done", Style = itemStyle };
        toggleItem.Click += (_, _) => _owner?.ToggleTask(task);
        menu.Items.Add(toggleItem);

        if (!task.IsCompleted && task.Repeat?.Next(DateTime.Now) is { } nextTime)
        {
            var skipItem = new MenuItem { Header = $"Skip to {MochiDock.Core.DateDisplay.Short(nextTime.Scheduled)}", Style = itemStyle };
            skipItem.Click += (_, _) =>
            {
                if (ReferenceEquals(task, _editingTask)) CancelEdit(rerender: false);
                _owner?.SkipTaskOccurrence(task);
            };
            menu.Items.Add(skipItem);
        }

        if (task.IsCompleted && task.DueTime != null)
        {
            var clearDueItem = new MenuItem { Header = "Remove due time", Style = itemStyle };
            clearDueItem.Click += (_, _) => ApplySnooze(task, TaskSnoozePreset.ClearDue);
            menu.Items.Add(clearDueItem);
        }

        menu.Items.Add(new Separator { Style = sepStyle });
        var deleteItem = new MenuItem { Header = task.RepeatText.Length > 0 ? "Delete repeating task" : "Delete task", Style = itemStyle };
        deleteItem.Click += (_, _) => DeleteTask(task);
        menu.Items.Add(deleteItem);

        int finished = _owner?.Tasks.Count(t => t.IsCompleted) ?? 0;
        if (finished > 0)
        {
            var clearItem = new MenuItem { Header = $"Clear finished tasks ({finished})", Style = itemStyle };
            clearItem.Click += (_, _) => ClearFinishedTasks();
            menu.Items.Add(clearItem);
        }

        menu.IsOpen = true;
    }

    private void PopulateRepeatMenu(ItemCollection items, Style itemStyle, Models.TodoTaskItem task)
    {
        var current = task.Repeat?.ParsedRule();
        void Add(string label, TaskRepeatRule? rule)
        {
            var item = new MenuItem { Header = label, IsChecked = Equals(current, rule), Style = itemStyle };
            item.Click += (_, _) =>
            {
                if (ReferenceEquals(task, _editingTask)) CancelEdit(rerender: false);
                _owner?.SetTaskRepeat(task, rule);
            };
            items.Add(item);
        }

        Add("Does not repeat", null);
        foreach (var rule in TaskRepeatInput.Choices(task.Repeat?.Scheduled ?? task.DueTime ?? _selected, current))
            Add(char.ToUpperInvariant(rule.Text[0]) + rule.Text[1..], rule);
    }

    // "Never", some periods, the day selected in the calendar when it lies ahead, and the current end.
    private void PopulateRepeatEndMenu(ItemCollection items, Style itemStyle, Models.TodoTaskItem task, TaskRepeatRule rule)
    {
        void Add(string label, DateTime? until)
        {
            var item = new MenuItem { Header = label, IsChecked = rule.Until == until, Style = itemStyle };
            item.Click += (_, _) =>
            {
                if (ReferenceEquals(task, _editingTask)) CancelEdit(rerender: false);
                _owner?.SetTaskRepeatEnd(task, until);
            };
            items.Add(item);
        }

        var from = task.Repeat!.Scheduled.Date;
        string Name(DateTime day) => MochiDock.Core.DateDisplay.Full(day);
        var choices = TaskRepeatInput.EndChoices(from);
        Add("Never", null);
        if (_selected.Date > from) Add($"On the selected day ({Name(_selected)})", _selected.Date);
        foreach (var (label, until) in choices.Where(c => c.Until != _selected.Date)) Add($"{label} ({Name(until)})", until);
        if (rule.Until is { } current && current != _selected.Date && choices.All(c => c.Until != current)) Add(Name(current), current);
    }

    private void PopulateSnoozeMenu(ItemCollection items, Style itemStyle, Style sepStyle, Models.TodoTaskItem task)
    {
        DateTime now = DateTime.Now;
        var tomorrow = AgendaLogic.ComputeSnoozeTarget(task.DueTime, task.AllDay, TaskSnoozePreset.Tomorrow, now);
        var nextWeek = AgendaLogic.ComputeSnoozeTarget(task.DueTime, task.AllDay, TaskSnoozePreset.NextWeek, now);
        string tomorrowHint = tomorrow.AllDay ? "All day" : tomorrow.DueTime!.Value.ToString("HH:mm");
        string nextWeekHint = nextWeek.AllDay
            ? MochiDock.Core.DateDisplay.Short(nextWeek.DueTime!.Value)
            : MochiDock.Core.DateDisplay.Short(nextWeek.DueTime!.Value) + nextWeek.DueTime.Value.ToString(" HH:mm");

        var choices = new (string Label, TaskSnoozePreset Preset)[]
        {
            ("+10 min", TaskSnoozePreset.Minutes10),
            ("+30 min", TaskSnoozePreset.Minutes30),
            ("+1 hour", TaskSnoozePreset.Hour1),
            ("+3 hours", TaskSnoozePreset.Hours3),
            ($"Tomorrow ({tomorrowHint})", TaskSnoozePreset.Tomorrow),
            ($"Next week ({nextWeekHint})", TaskSnoozePreset.NextWeek),
        };
        foreach (var (label, preset) in choices)
        {
            var item = new MenuItem { Header = label, Style = itemStyle };
            var chosen = preset;
            item.Click += (_, _) => ApplySnooze(task, chosen);
            items.Add(item);
        }

        if (task.DueTime != null)
        {
            items.Add(new Separator { Style = sepStyle });
            var clearItem = new MenuItem { Header = "Remove due time", Style = itemStyle };
            clearItem.Click += (_, _) => ApplySnooze(task, TaskSnoozePreset.ClearDue);
            items.Add(clearItem);
        }
    }

    private void ApplySnooze(Models.TodoTaskItem task, TaskSnoozePreset preset)
    {
        if (ReferenceEquals(task, _editingTask)) CancelEdit(rerender: false);
        _owner?.SnoozeTask(task, preset);
    }
}
