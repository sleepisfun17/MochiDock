using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using MochiDock.Core;
using MochiDock.ViewModels;
using Brush = System.Windows.Media.Brush;
using UserControl = System.Windows.Controls.UserControl;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Orientation = System.Windows.Controls.Orientation;

namespace MochiDock.Views.Cards;

/// <summary>One habit as the card shows it.</summary>
public sealed record HabitRow(string Id, string Name, bool DoneToday, int Streak, int Best);

/// <summary>Everything the Countdowns card draws; built from the view model, or by the card-design harness from fixtures.</summary>
public sealed record CountdownsModel(IReadOnlyList<UpcomingCountdown> Upcoming, IReadOnlyList<HabitRow> Habits);

/// <summary>The Countdowns tab: countdowns (with each country's next holiday and the birthday) and today's habits.</summary>
public partial class CountdownsCardView : UserControl
{
    private MainViewModel? _vm;
    private string? _editingId;
    private bool _yearly;
    private bool _inCapsule = true;

    public CountdownsCardView()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach(DataContext as MainViewModel);
        Unloaded += (_, _) => Attach(null);
        DataContextChanged += (_, _) => { if (IsLoaded) Attach(DataContext as MainViewModel); };
        UpdateToggles();
    }

    private void Attach(MainViewModel? vm)
    {
        if (_vm != null) { _vm.PropertyChanged -= OnVmChanged; _vm.ActivityChanged -= Rebuild; }
        _vm = vm;
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;
        _vm.ActivityChanged += Rebuild;
        Rebuild();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.UpcomingCountdowns) or nameof(MainViewModel.Habits)) Rebuild();
    }

    // A drawing mistake must not take the app down (an exception in Loaded ends the dispatcher): log it and say so in the card.
    private void Rebuild()
    {
        if (_vm is not { } vm) return;
        try
        {
            var habits = vm.Habits.Select(h => new HabitRow(h.Id, h.Name, vm.IsHabitDoneToday(h.Id), vm.HabitCurrentStreak(h.Id), vm.HabitBestStreak(h.Id))).ToList();
            Render(new CountdownsModel(vm.UpcomingCountdowns, habits));
        }
        catch (Exception ex)
        {
            MochiDock.Services.AppLog.Warn("Countdowns card", ex);
            CountdownList.Children.Clear();
            CountdownList.Children.Add(Muted("Countdowns could not be drawn. Details are in the log."));
        }
    }

    /// <summary>Draws both panes from plain data (no view model needed).</summary>
    public void Render(CountdownsModel model)
    {
        CountdownList.Children.Clear();
        for (int i = 0; i < model.Upcoming.Count; i++) CountdownList.Children.Add(CountdownRow(model.Upcoming[i], last: i == model.Upcoming.Count - 1));
        if (model.Upcoming.Count == 0) CountdownList.Children.Add(Empty("Nothing to count down to yet"));
        CountdownsCount.Foreground = (Brush)FindResource("IslandMutedInkBrush");
        CountdownsCount.Text = model.Upcoming.Count switch { 0 => "", 1 => "1 upcoming", var n => $"{n} upcoming" };

        HabitList.Children.Clear();
        for (int i = 0; i < model.Habits.Count; i++) HabitList.Children.Add(HabitRowElement(model.Habits[i], last: i == model.Habits.Count - 1));
        if (model.Habits.Count == 0) HabitList.Children.Add(Empty("Add a small daily habit · ticking one cares for your mascot"));
        int done = model.Habits.Count(h => h.DoneToday);
        HabitsCount.Text = model.Habits.Count > 0 ? $"{done} of {model.Habits.Count} done" : "";
    }

    // ---- Rows ----

    private FrameworkElement CountdownRow(UpcomingCountdown c, bool last)
    {
        var row = new Grid { Background = System.Windows.Media.Brushes.Transparent, MinHeight = 38 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });

        var title = new StackPanel { Orientation = Orientation.Horizontal };
        if (c.Country is { } country)
        {
            var flag = HolidayLabel.Flag(country);
            flag.Margin = new Thickness(0, 0, 6, 0);
            flag.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(flag);
        }
        title.Children.Add(new TextBlock { Text = c.Title, Style = (Style)FindResource("CardBodyText"), TextTrimming = TextTrimming.CharacterEllipsis });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(title);
        text.Children.Add(new TextBlock
        {
            Text = DateDisplay.Full(c.Date) + (c.IsAutomatic ? " · automatic" : c.ShowInCapsule ? "" : " · not in the capsule"),
            Style = (Style)FindResource("CardCaptionText"),
            Foreground = (Brush)FindResource("IslandMutedInkBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        row.Children.Add(text);

        var days = new TextBlock
        {
            Text = CountdownPolicy.DaysLeftText(c.DaysLeft),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 4, 0),
            FontWeight = (FontWeight)FindResource("IslandSmallLabelWeight"),
            Foreground = (Brush)FindResource(c.DaysLeft <= CountdownPolicy.CapsuleDays ? "IslandAccentBrush" : "IslandSecondaryInkBrush"),
        };
        Grid.SetColumn(days, 1);
        row.Children.Add(days);

        if (!c.IsAutomatic)
        {
            var id = c.Id;
            row.Cursor = System.Windows.Input.Cursors.Hand;
            row.ToolTip = "Click to edit";
            row.MouseLeftButtonUp += (_, _) => BeginEdit(id);
            var delete = HoverDelete(row, $"Delete {c.Title}", () => { _vm?.DeleteCountdown(id); if (_editingId == id) EndEdit(); });
            Grid.SetColumn(delete, 2);
            row.Children.Add(delete);
        }
        return Divided(row, last);
    }

    private FrameworkElement HabitRowElement(HabitRow habit, bool last)
    {
        var row = new Grid { Background = System.Windows.Media.Brushes.Transparent, MinHeight = 34 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });

        var check = new CheckBox
        {
            Style = (Style)FindResource("ModernDarkCheckBox"),
            Content = habit.Name,
            IsChecked = habit.DoneToday,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var id = habit.Id;
        check.Click += (_, _) => _vm?.SetHabitDone(id, check.IsChecked == true);
        row.Children.Add(check);

        var streak = new TextBlock
        {
            Text = habit.Streak > 0 ? $"{habit.Streak}-day streak" : "",
            ToolTip = $"Best: {habit.Best} days",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 4, 0),
            Style = (Style)FindResource("CardCaptionText"),
            Foreground = (Brush)FindResource("IslandSecondaryInkBrush"),
        };
        Grid.SetColumn(streak, 1);
        row.Children.Add(streak);

        var delete = HoverDelete(row, $"Delete {habit.Name}", () => _vm?.DeleteHabit(id));
        Grid.SetColumn(delete, 2);
        row.Children.Add(delete);
        return Divided(row, last);
    }

    /// <summary>A row with a hairline under it (none under the last one).</summary>
    private FrameworkElement Divided(FrameworkElement row, bool last) => new Border
    {
        Child = row,
        BorderBrush = (Brush)FindResource("IslandSubCardBorderBrush"),
        BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1),
        Padding = new Thickness(0, 3, 0, 3),
    };

    /// <summary>A small ✕ that shows while the pointer is over its row (and while it has keyboard focus).</summary>
    private Button HoverDelete(FrameworkElement row, string name, Action onClick)
    {
        var button = new Button
        {
            Style = (Style)FindResource("IslandIconButton"),
            Content = new TextBlock { Text = "✕", FontSize = 10, Foreground = (Brush)FindResource("IslandMutedInkBrush") },
            ToolTip = name,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Opacity = 0,
        };
        AutomationProperties.SetName(button, name);
        button.Click += (_, e) => { e.Handled = true; onClick(); };
        row.MouseEnter += (_, _) => button.Opacity = 1;
        row.MouseLeave += (_, _) => { if (!button.IsKeyboardFocused) button.Opacity = 0; };
        button.GotKeyboardFocus += (_, _) => button.Opacity = 1;
        button.LostKeyboardFocus += (_, _) => { if (!row.IsMouseOver) button.Opacity = 0; };
        return button;
    }

    private TextBlock Muted(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)FindResource("CardCaptionText"),
        Foreground = (Brush)FindResource("IslandMutedInkBrush"),
    };

    /// <summary>The empty state, centred in the list area.</summary>
    private FrameworkElement Empty(string text)
    {
        var t = Muted(text);
        t.TextAlignment = TextAlignment.Center;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(8, 40, 8, 0);
        return t;
    }

    // ---- Add and edit ----

    private void UpdateToggles()
    {
        // Accent ink on the active tab background when on; muted ink when off.
        YearlyIcon.Stroke = (Brush)FindResource(_yearly ? "IslandAccentBrush" : "IslandMutedInkBrush");
        CapsuleIcon.Stroke = (Brush)FindResource(_inCapsule ? "IslandAccentBrush" : "IslandMutedInkBrush");
        YearlyToggle.SetResourceReference(BackgroundProperty, _yearly ? "IslandTabActiveBrush" : "IslandIconButtonBackgroundBrush");
        CapsuleToggle.SetResourceReference(BackgroundProperty, _inCapsule ? "IslandTabActiveBrush" : "IslandIconButtonBackgroundBrush");
        AutomationProperties.SetHelpText(YearlyToggle, _yearly ? "On" : "Off");
        AutomationProperties.SetHelpText(CapsuleToggle, _inCapsule ? "On" : "Off");
    }

    private void YearlyToggle_Click(object sender, RoutedEventArgs e) { _yearly = !_yearly; UpdateToggles(); }
    private void CapsuleToggle_Click(object sender, RoutedEventArgs e) { _inCapsule = !_inCapsule; UpdateToggles(); }

    private void BeginEdit(string id)
    {
        if (_vm?.FindCountdown(id) is not { } c) return;
        _editingId = id;
        CountdownTitleBox.Text = c.Title;
        CountdownDateBox.Text = c.Date;
        _yearly = c.RepeatsYearly;
        _inCapsule = c.ShowInCapsule;
        UpdateToggles();
        SaveCountdownButton.Content = "Save";
        SaveCountdownButton.ToolTip = "Save (Enter) · Esc cancels";
        ClearError();
        CountdownTitleBox.Focus();
    }

    private void EndEdit()
    {
        _editingId = null;
        CountdownTitleBox.Text = CountdownDateBox.Text = "";
        _yearly = false;
        _inCapsule = true;
        UpdateToggles();
        SaveCountdownButton.Content = "+";
        SaveCountdownButton.ToolTip = "Add (Enter)";
        ClearError();
    }

    private void SaveCountdown_Click(object sender, RoutedEventArgs e) => SaveCountdown();

    private void CountdownBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SaveCountdown(); e.Handled = true; }
        else if (e.Key == Key.Escape && _editingId != null) { EndEdit(); e.Handled = true; }
        else ClearError();
    }

    private void SaveCountdown()
    {
        if (_vm == null) return;
        string title = CountdownTitleBox.Text.Trim();
        if (title.Length == 0) { ShowError("Give it a name"); return; }
        if (ParseDate(CountdownDateBox.Text) is not { } date) { ShowError("Date like 2027-03-14"); return; }
        if (!_yearly && date < DateTime.Today) { ShowError("That date has passed"); return; }
        _vm.SaveCountdown(_editingId, title, date, _yearly, _inCapsule);
        EndEdit();
    }

    /// <summary>"2027-03-14" first, then the date as people write it where they are.</summary>
    private static DateTime? ParseDate(string text)
    {
        text = (text ?? "").Trim();
        if (CountdownPolicy.ParseDate(text) is { } iso) return iso;
        return DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out var d) ? d.Date : null;
    }

    // The error takes the header's count slot (red), so the panes never change height.
    private bool _showingError;

    private void ShowError(string message)
    {
        _showingError = true;
        CountdownsCount.Text = message;
        CountdownsCount.Foreground = (Brush)FindResource("IslandRedBrush");
    }

    private void ClearError()
    {
        if (!_showingError) return;
        _showingError = false;
        Rebuild();
    }

    // ---- Habits ----

    private void AddHabit_Click(object sender, RoutedEventArgs e) => AddHabit();

    private void HabitNameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { AddHabit(); e.Handled = true; }
    }

    private void AddHabit()
    {
        if (_vm?.AddHabit(HabitNameBox.Text) == true) HabitNameBox.Text = "";
    }
}
