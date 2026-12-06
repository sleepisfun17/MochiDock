using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;
using Button = System.Windows.Controls.Button;

namespace MochiDock.Views.Cards;

/// <summary>One of today's faces as the Room shows it.</summary>
public sealed record RoomFace(string Label, int Minutes);

/// <summary>Everything the Room card draws; built from the view model, or by the card-design harness from fixtures.</summary>
/// <param name="Faces">Today's faces worn longest.</param>
/// <param name="Unlocked">Accessory ids unlocked so far.</param>
/// <param name="Worn">The accessory worn now, or null.</param>
public sealed record RoomModel(string Name, int PetsToday, int PetsAll, CareStreakResult Streak,
    IReadOnlyList<RoomFace> Faces, IReadOnlyCollection<string> Unlocked, string? Worn);

/// <summary>The Room tab: the mascot, pets today, the care streak, today's faces and the accessory shelf.</summary>
public partial class RoomCardView : UserControl
{
    private MainViewModel? _vm;

    public RoomCardView()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach(DataContext as MainViewModel);
        Unloaded += (_, _) => Attach(null);
        IsVisibleChanged += (_, _) => { if (IsVisible) Rebuild(); };
    }

    private void Attach(MainViewModel? vm)
    {
        if (_vm != null) _vm.ActivityChanged -= Rebuild;
        _vm = vm;
        if (_vm == null) return;
        _vm.ActivityChanged += Rebuild;
        Rebuild();
    }

    // A drawing mistake must not take the app down (an exception in Loaded ends the dispatcher): log it and say so in the card.
    private void Rebuild()
    {
        if (_vm is not { } vm || !IsLoaded) return;
        try
        {
            var today = vm.Activity.Find(DateTime.Today) ?? new DayActivity();
            var faces = (today.MoodMinutes ?? new())
                .Where(m => m.Value > 0 && Enum.TryParse<MascotMood>(m.Key, out _))
                .OrderByDescending(m => m.Value).Take(4)
                .Select(m => new RoomFace(MascotBadge.MoodLabel(Enum.Parse<MascotMood>(m.Key)), m.Value)).ToList();
            Render(new RoomModel(vm.CurrentMascotName, today.Pets, vm.Activity.Days.Values.Sum(d => d?.Pets ?? 0), vm.CareStreakNow,
                faces, vm.Activity.UnlockedAccessories, vm.WornAccessory));
        }
        catch (Exception ex)
        {
            MochiDock.Services.AppLog.Warn("Room card", ex);
            MoodText.Text = "The room could not be drawn. Details are in the log.";
        }
    }

    /// <summary>Draws the room from plain data (no view model needed).</summary>
    public void Render(RoomModel model)
    {
        NameText.Text = $"{model.Name}'s room";
        PetsText.Text = $"Petted {model.PetsToday} today · {model.PetsAll} in all";
        StreakText.Text = model.Streak.Current.ToString();
        StreakUnit.Text = model.Streak.Current == 1 ? "day" : "days";
        BestText.Text = $"Best {model.Streak.Best}";
        MoodText.Text = model.Faces.Count > 0
            ? string.Join(" · ", model.Faces.Select(f => $"{f.Label} {FormatMinutes(f.Minutes)}"))
            : "Nothing logged yet today.";

        Shelf.Children.Clear();
        foreach (var item in AccessoryCatalog.All)
        {
            bool unlocked = model.Unlocked.Contains(item.Id, StringComparer.OrdinalIgnoreCase);
            bool wearing = string.Equals(model.Worn, item.Id, StringComparison.OrdinalIgnoreCase);
            var button = new Button
            {
                Style = (Style)FindResource(wearing ? "IslandChipDoneButtonStyle" : "IslandChipButtonStyle"),
                Content = unlocked ? item.Name : $"{item.Name} · {item.StreakDays}d",
                IsEnabled = unlocked,
                Margin = new Thickness(0, 0, 6, 6),
                ToolTip = unlocked ? (wearing ? "Take it off" : "Wear it") : $"Unlocks at a {item.StreakDays}-day care streak",
            };
            System.Windows.Automation.AutomationProperties.SetName(button, unlocked ? $"{item.Name}{(wearing ? ", worn" : "")}" : $"{item.Name}, locked");
            var id = item.Id;
            button.Click += (_, _) => { _vm?.WearAccessory(wearing ? null : id); Rebuild(); };
            Shelf.Children.Add(button);
        }
    }

    private static string FormatMinutes(int minutes) => minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{minutes}m";
}
