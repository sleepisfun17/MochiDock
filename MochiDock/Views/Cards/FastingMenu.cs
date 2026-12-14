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
        var status = owner.GetQadhaStatus(date);
        menu.Items.Add(new MenuItem { Header = DateDisplay.Short(date), IsEnabled = false, Style = itemStyle });
        foreach (var action in actions)
        {
            var chosen = action;
            if (chosen == FastingAction.AutoPlan)
                menu.Items.Add(new Separator { Style = (Style)target.FindResource("ModernTraySeparatorStyle") });
            var item = new MenuItem { Header = FastingPolicy.ActionLabel(chosen, date, status, DateTime.Today), Style = itemStyle };
            item.Click += (_, _) =>
            {
                if (chosen == FastingAction.AutoPlan && !ConfirmRebuild(owner, target)) return;
                owner.ApplyFastingAction(date, chosen);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
        return true;
    }

    /// <summary>Asks before rebuilding replaces plans for later days, including ones added by hand.</summary>
    public static bool ConfirmRebuild(MainViewModel owner, FrameworkElement source) =>
        !owner.HasFuturePlans || MochiDialog.Confirm(new DialogSpec("Rebuild all future plans?",
            "Every planned fast after today is replaced, including ones you added yourself. Fasts you have done are kept.",
            ConfirmText: "Rebuild", DefaultCancel: true), Window.GetWindow(source));
}
