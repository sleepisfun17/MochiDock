using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.ViewModels;
using Brush = System.Windows.Media.Brush;
using UserControl = System.Windows.Controls.UserControl;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using Binding = System.Windows.Data.Binding;
using Ellipse = System.Windows.Shapes.Ellipse;
using Rectangle = System.Windows.Shapes.Rectangle;
using Shape = System.Windows.Shapes.Shape;

namespace MochiDock.Views.Cards;

/// <summary>One habit as the card shows it.</summary>
public sealed record HabitRow(string Id, string Name, bool DoneToday, int Streak, int Best);

/// <summary>Everything the Countdowns card draws; built from the view model, or by the card-design harness from fixtures.</summary>
public sealed record CountdownsModel(IReadOnlyList<UpcomingCountdown> Upcoming, IReadOnlyList<HabitRow> Habits, bool HasCalendar);

/// <summary>The Countdowns tab: countdowns (the linked calendars' all-day events, each country's next holiday and the birthday) and
/// today's habits.</summary>
public partial class CountdownsCardView : UserControl
{
    private MainViewModel? _vm;
    /// <summary>The open "New habit" box, in the place of the "+" chip; it stays across redraws so typing is not lost.</summary>
    private TextBox? _newHabitBox;

    public CountdownsCardView()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach(DataContext as MainViewModel);
        Unloaded += (_, _) => Attach(null);
        DataContextChanged += (_, _) => { if (IsLoaded) Attach(DataContext as MainViewModel); };
        MochiDock.Services.ThemeService.RedrawOnThemeChange(this, Rebuild);
    }

    private void Attach(MainViewModel? vm)
    {
        if (_vm != null) { _vm.PropertyChanged -= OnVmChanged; _vm.ActivityChanged -= Rebuild; }
        _vm = vm;
        if (_vm == null) { _historyHabit = null; return; }   // opens on the countdowns next time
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
            Render(new CountdownsModel(vm.UpcomingCountdowns, habits, vm.HasCalendar));
            RenderHistory(vm);
        }
        catch (Exception ex)
        {
            MochiDock.Services.AppLog.Warn("Countdowns card", ex);
            CountdownEmptyPanel.Visibility = Visibility.Collapsed;
            CountdownList.Children.Clear();
            CountdownList.Children.Add(Muted("Countdowns could not be drawn. Details are in the log."));
        }
    }

    /// <summary>Draws the list and the habit strip from plain data (no view model needed).</summary>
    public void Render(CountdownsModel model)
    {
        CountdownList.Children.Clear();
        for (int i = 0; i < model.Upcoming.Count; i++) CountdownList.Children.Add(CountdownRow(model.Upcoming[i], last: i == model.Upcoming.Count - 1));
        CountdownsCount.Text = model.Upcoming.Count switch { 0 => "", 1 => "1 upcoming", var n => $"{n} upcoming" };
        CountdownEmpty.Text = model.HasCalendar
            ? "No all-day events in the next 60 days."
            : "Link a calendar in Settings › Calendar to count down to its all-day events.";
        CountdownEmptyPanel.Visibility = model.Upcoming.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OpenCalendarSettingsBtn.Visibility = model.Upcoming.Count == 0 && !model.HasCalendar ? Visibility.Visible : Visibility.Collapsed;

        int done = model.Habits.Count(h => h.DoneToday);
        HabitsLabel.Text = model.Habits.Count > 0 ? $"Habits · {done} of {model.Habits.Count} today" : "Habits · add a daily habit";
        HistoryButton.Visibility = model.Habits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // The open "New habit" box is left in place (removing it would take the keyboard focus away); everything else is redrawn.
        for (int i = HabitChips.Children.Count - 1; i >= 0; i--)
            if (!ReferenceEquals(HabitChips.Children[i], _newHabitBox)) HabitChips.Children.RemoveAt(i);
        for (int i = 0; i < model.Habits.Count; i++) HabitChips.Children.Insert(i, HabitChip(model.Habits[i]));
        if (_newHabitBox == null) HabitChips.Children.Add(AddHabitChip());
    }

    private void OpenCalendarSettings_Click(object sender, RoutedEventArgs e)
    {
        App.OpenSettings(MochiDock.Core.SettingsSections.Calendar);
    }

    // ---- Rows ----

    private FrameworkElement CountdownRow(UpcomingCountdown c, bool last)
    {
        var row = new Grid { MinHeight = 38 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        if (Marker(c) is { } marker) row.Children.Add(marker);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = c.Title,
            Style = (Style)FindResource("CardBodyText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = c.Title,
        });
        string source = c.Id switch
        {
            "auto-birthday" => "birthday",
            _ when c.Id.StartsWith("auto-holiday-", StringComparison.Ordinal) => "holiday",
            _ => c.CalendarName ?? "",
        };
        text.Children.Add(new TextBlock
        {
            Text = DateDisplay.Full(c.Date) + (source.Length > 0 ? $" · {source}" : ""),
            Style = (Style)FindResource("CardCaptionText"),
            Foreground = (Brush)FindResource("IslandMutedInkBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var days = new TextBlock
        {
            Text = CountdownPolicy.DaysLeftText(c.DaysLeft),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            FontWeight = (FontWeight)FindResource("IslandSmallLabelWeight"),
            Foreground = (Brush)FindResource(c.DaysLeft <= CountdownPolicy.SoonDays ? "IslandAccentBrush" : "IslandSecondaryInkBrush"),
        };
        Grid.SetColumn(days, 2);
        row.Children.Add(days);
        return Divided(row, last);
    }

    /// <summary>A cake for the birthday, the country's flag for a holiday, a dot in the calendar's colour for a calendar event, a red one for the user's own days off;
    /// otherwise nothing.</summary>
    private FrameworkElement? Marker(UpcomingCountdown c)
    {
        if (c.Id == "auto-birthday") return Cake();
        if (c.Country is { } country)
        {
            var flag = HolidayLabel.Flag(country);
            flag.Margin = new Thickness(0, 0, 6, 0);
            flag.VerticalAlignment = VerticalAlignment.Center;
            return flag;
        }
        bool own = c.Id.StartsWith("myday-", StringComparison.Ordinal);
        if (!own && string.IsNullOrEmpty(c.CalendarColor)) return null;
        return new Ellipse
        {
            Width = 8,
            Height = 8,
            // Centred in a flag's width (17) plus its 6 gap, so calendar and holiday titles start at the same x.
            Margin = new Thickness(4.5, 0, 10.5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Fill = (Brush)FindResource(own ? "IslandNegativeBrush" : CalendarFeedPolicy.BrushKey(c.CalendarColor)),
        };
    }

    /// <summary>A small cake in theme colours (WPF draws an emoji in one colour), a flag's width so the titles line up.</summary>
    private FrameworkElement Cake()
    {
        // The calendar palette's purple, not the accent: Dark's accent is near-white, which read as grey again.
        var accent = (Brush)FindResource("IslandPurpleBrush");
        var cake = new Grid { Width = 17, Height = 15, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        // Stacked from the bottom: the base, the candle on it, the flame just above. Odd widths keep all three centred on whole pixels.
        void Add(Shape shape, double width, double height, double bottom, Brush fill)
        {
            shape.Width = width;
            shape.Height = height;
            shape.Fill = fill;
            shape.HorizontalAlignment = HorizontalAlignment.Center;
            shape.VerticalAlignment = VerticalAlignment.Bottom;
            shape.Margin = new Thickness(0, 0, 0, bottom);
            cake.Children.Add(shape);
        }
        Add(new Rectangle { RadiusX = 2.5, RadiusY = 2.5 }, 13, 7, 0, accent);
        Add(new Rectangle { RadiusX = 1, RadiusY = 1 }, 3, 4, 7, accent);
        Add(new Ellipse(), 3, 3, 12, (Brush)FindResource("IslandWarningBrush"));
        return cake;
    }

    /// <summary>A row with a hairline under it (none under the last one).</summary>
    private FrameworkElement Divided(FrameworkElement row, bool last) => new Border
    {
        Child = row,
        BorderBrush = (Brush)FindResource("IslandSubCardBorderBrush"),
        BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1),
        Padding = new Thickness(0, 3, 0, 3),
    };

    private TextBlock Muted(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)FindResource("CardCaptionText"),
        Foreground = (Brush)FindResource("IslandMutedInkBrush"),
    };

    // ---- Habits ----

    /// <summary>Every chip, the "+" chip and the "New habit" box share this height, so the strip never jumps.</summary>
    private const double ChipHeight = 24;

    private Button Chip(string text, bool done = false)
    {
        var button = new Button
        {
            Style = (Style)FindResource(done ? "IslandChipDoneButtonStyle" : "IslandChipButtonStyle"),
            Height = ChipHeight,
            MinWidth = ChipHeight,
            Margin = new Thickness(0, 0, 6, 6),
        };
        var label = new TextBlock
        {
            Text = text,
            Style = (Style)FindResource("CardBodyText"),
            MaxWidth = 140,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        // The text takes the button's ink, which differs between a ticked and an open chip.
        label.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Button.Foreground)) { Source = button });
        button.Content = label;
        return button;
    }

    private Button HabitChip(HabitRow habit)
    {
        var button = Chip((habit.DoneToday ? "✓ " : "") + habit.Name, habit.DoneToday);
        button.ToolTip = habit.Streak > 0 ? $"{habit.Streak}-day streak · best {habit.Best}" : $"No streak yet · best {habit.Best}";
        AutomationProperties.SetName(button, $"{habit.Name}, {(habit.DoneToday ? "done" : "not done")}");
        var id = habit.Id;
        bool done = habit.DoneToday;
        button.Click += (_, _) => { _vm?.SetHabitDone(id, !done); Rebuild(); };

        button.ContextMenu = Menu(("Show history", () => OpenHistory(id)), ("Delete habit", () => { _vm?.DeleteHabit(id); Rebuild(); }));
        return button;
    }

    /// <summary>A right-click menu in the dock's menu style.</summary>
    private ContextMenu Menu(params (string Header, Action Action)[] items)
    {
        var menu = new ContextMenu();
        // The menu styles live in the dock window, which the card-design harness does not have.
        if (TryFindResource("ModernTrayMenuStyle") is Style menuStyle) menu.Style = menuStyle;
        foreach (var (header, action) in items)
        {
            var item = new MenuItem { Header = header };
            if (TryFindResource("ModernTrayMenuItemStyle") is Style itemStyle) item.Style = itemStyle;
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        return menu;
    }

    private Button AddHabitChip()
    {
        var button = Chip("+");
        button.ToolTip = "Add a habit";
        AutomationProperties.SetName(button, "Add a habit");
        button.Click += (_, _) => OpenNewHabitBox(button);
        return button;
    }

    private void OpenNewHabitBox(Button addChip)
    {
        int at = HabitChips.Children.IndexOf(addChip);
        if (at < 0) return;
        // Chip-sized, not the 30-px settings text box, so opening it does not make the strip taller.
        var box = new TextBox
        {
            Width = 120,
            Height = ChipHeight,
            MinHeight = 0,
            Padding = new Thickness(8, 0, 8, 0),
            FontSize = 12,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 6),
        };
        MochiDock.Controls.TextBoxHint.SetText(box, "New habit");
        AutomationProperties.SetName(box, "New habit");
        box.KeyDown += NewHabitBox_KeyDown;
        // Redrawn after the focus change has finished; text already typed keeps the box open.
        box.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(box, _newHabitBox) && !box.IsKeyboardFocused && string.IsNullOrWhiteSpace(box.Text)) CloseNewHabitBox();
        });
        box.Loaded += (_, _) => box.Focus();
        _newHabitBox = box;
        HabitChips.Children.RemoveAt(at);
        HabitChips.Children.Insert(at, box);
    }

    private void NewHabitBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (string.IsNullOrWhiteSpace(box.Text)) return;
            string name = box.Text;
            bool hadFocus = box.IsKeyboardFocused;   // asked first: AddHabit redraws the strip, which removes the box
            _newHabitBox = null;
            _vm?.AddHabit(name);
            Rebuild();
            if (hadFocus) MoveFocusToAddChip();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseNewHabitBox();
        }
    }

    private void CloseNewHabitBox()
    {
        if (_newHabitBox == null) return;
        bool hadFocus = _newHabitBox?.IsKeyboardFocused ?? false;
        _newHabitBox = null;
        Rebuild();
        if (hadFocus) MoveFocusToAddChip();
    }

    // Keyboard focus can stay on a removed text box, and the dock stays open while an editable box has it: hand it to the new
    // "+" chip, or drop it.
    private void MoveFocusToAddChip()
    {
        if (HabitChips.Children.Count > 0 && HabitChips.Children[HabitChips.Children.Count - 1] is Button add && add.Focus()) return;
        Keyboard.ClearFocus();
    }
}
