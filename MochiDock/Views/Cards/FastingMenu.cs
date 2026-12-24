using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.ViewModels;
using ContextMenu = System.Windows.Controls.ContextMenu;

namespace MochiDock.Views.Cards;

/// <summary>The right-click menu for one day's qadha fast, shared by the Today calendar and the Prayer card's list.</summary>
internal static class FastingMenu
{
    /// <summary>Opens the menu at the pointer, with the items <paramref name="more"/> adds below. False when the day offers nothing (Eid, Tashriq, Ramadan).</summary>
    public static bool Open(FrameworkElement target, MainViewModel owner, DateTime date, Action<ContextMenu>? more = null)
    {
        int offset = owner.Fasting.Data.RamadanStartOffsetDays;
        string? status = FastingPolicy.IsRamadan(date, offset) ? owner.GetRamadanStatus(date) : owner.GetQadhaStatus(date);
        var actions = owner.EnableFastingTracker ? FastingPolicy.ActionsFor(date, status, DateTime.Today, offset) : [];
        if (actions.Count == 0 && more == null) return false;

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
            var chosen = action;
            if (chosen == FastingAction.AutoPlan)
                menu.Items.Add(new Separator { Style = (Style)target.FindResource("ModernTraySeparatorStyle") });
            var item = new MenuItem { Header = FastingPolicy.ActionLabel(chosen, date, status, DateTime.Today), Style = itemStyle };
            item.Click += (_, _) =>
            {
                if (chosen == FastingAction.AutoPlan && !ConfirmRebuild(owner, target)) return;
                bool wasFirstMissed = chosen == FastingAction.RamadanMissed && owner.GetRamadanStatus(date) != FastingPolicy.StatusMissed
                    && !owner.Fasting.Data.RamadanDays.Values.Any(v => string.Equals(v, FastingPolicy.StatusMissed, StringComparison.OrdinalIgnoreCase));
                owner.ApplyFastingAction(date, chosen);
                if (wasFirstMissed)
                    MochiDialog.Confirm(new DialogSpec("Missed Ramadan day",
                        "Missed days are added to what you owe. Lower your count if you already included them.",
                        ConfirmText: "OK", CancelText: ""), Window.GetWindow(target));
            };
            menu.Items.Add(item);
        }
        if (more != null)
        {
            if (actions.Count > 0) menu.Items.Add(new Separator { Style = (Style)target.FindResource("ModernTraySeparatorStyle") });
            more(menu);
        }
        menu.IsOpen = true;
        return true;
    }

    /// <summary>Asks before rebuilding replaces the automatic plans for later days.</summary>
    public static bool ConfirmRebuild(MainViewModel owner, FrameworkElement source) =>
        !owner.HasFuturePlans || MochiDialog.Confirm(new DialogSpec("Rebuild the automatic plan?",
            "Days you planned yourself stay, and so do fasts you have done.",
            ConfirmText: "Rebuild", DefaultCancel: true), Window.GetWindow(source));
}
