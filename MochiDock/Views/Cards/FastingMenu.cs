using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.ViewModels;
using ContextMenu = System.Windows.Controls.ContextMenu;

namespace MochiDock.Views.Cards;

/// <summary>The right-click menu for one day's qadha fast, shared by the Today calendar and the Prayer card's list.</summary>
internal static class FastingMenu
{
    /// <summary>Opens the menu at the pointer. False when the day offers nothing (Eid, Tashriq, Ramadan).</summary>
    public static bool Open(FrameworkElement target, MainViewModel owner, DateTime date)
    {
        var actions = FastingPolicy.ActionsFor(date, owner.GetQadhaStatus(date), DateTime.Today,
            owner.Fasting.Data.RamadanStartOffsetDays);
        if (actions.Count == 0) return false;

        var itemStyle = (Style)target.FindResource("ModernTrayMenuItemStyle");
        var menu = new ContextMenu
        {
            Style = (Style)target.FindResource("ModernTrayMenuStyle"),
            PlacementTarget = target,
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
        };
        menu.Items.Add(new MenuItem { Header = DateDisplay.Short(date), IsEnabled = false, Style = itemStyle });
        foreach (var action in actions)
        {
            var item = new MenuItem { Header = Label(action), Style = itemStyle };
            var chosen = action;
            item.Click += (_, _) => owner.ApplyFastingAction(date, chosen);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
        return true;
    }

    private static string Label(FastingAction action) => action switch
    {
        FastingAction.Plan => "Plan qadha",
        FastingAction.Unplan => "Remove from plan",
        FastingAction.MarkDone => "Mark done",
        FastingAction.NotDone => "Not done",
        _ => "Auto-plan again",
    };
}
