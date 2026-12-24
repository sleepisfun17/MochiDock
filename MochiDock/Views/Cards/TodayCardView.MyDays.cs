using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.ViewModels;
using ContextMenu = System.Windows.Controls.ContextMenu;

namespace MochiDock.Views.Cards;

public partial class TodayCardView
{
    /// <summary>A day's right-click items for the user's own days. The calendar redraws when the list changes.</summary>
    internal static void AddMyDayItems(ContextMenu menu, MainViewModel owner, DateTime date)
    {
        var target = (FrameworkElement)menu.PlacementTarget;
        var itemStyle = (Style)target.FindResource("ModernTrayMenuItemStyle");
        void Add(string header, bool isChecked, Action click)
        {
            var item = new MenuItem { Header = header, IsChecked = isChecked, Style = itemStyle };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        void Kind(string header, string kind, MyDayHit? here) =>
            Add(header, here?.Day.Kind == kind, () => { if (here?.Day.Kind != kind) owner.ChangeMyDays(days => MyDays.Mark(days, date, kind, DateTimeOffset.UtcNow)); });

        var mine = MyDays.On(owner.OwnDays, date);
        if (mine is { Day.Kind: MyDay.Leave } leave)
        {
            bool taken = leave.Status == MyDayStatus.LeaveTaken;
            Add("Taking leave", taken, () => owner.ChangeMyDays(days => MyDays.SetTaken(days, leave.Day.Id, date, !taken, DateTimeOffset.UtcNow)));
            menu.Items.Add(new Separator { Style = (Style)target.FindResource("ModernTraySeparatorStyle") });
        }
        Kind("Day off", MyDay.Off, mine);
        Kind("Leave recommended (有給推奨日)", MyDay.Leave, mine);
        Kind("Work day", MyDay.Work, mine);
        if (mine is { } there)
        {
            // Removing a break removes all of it, so its dates are named.
            string dates = there.Day.From == there.Day.To && !there.Day.Yearly ? "" : $" ({MyDayText.Dates(there.Day)})";
            Add($"Remove \"{there.Day.Name}\"{dates}", false, () => owner.ChangeMyDays(days => MyDays.Delete(days, there.Day.Id, DateTimeOffset.UtcNow)));
        }
        Add("My days…", false, () => App.OpenSettings(SettingsSections.Calendar));
    }
}

/// <summary>How the dates of an own day are written in menus and settings.</summary>
internal static class MyDayText
{
    public static string Dates(MyDay day)
    {
        if (MyDays.ParseDate(day.From) is not { } from || MyDays.ParseDate(day.To) is not { } to) return "";
        return Dates(from, to, day.Yearly);
    }

    public static string Dates(DateTime from, DateTime to, bool yearly)
    {
        string text = DateDisplay.Short(from) + (to > from ? " – " + DateDisplay.Short(to) : "");
        return yearly ? text + ", every year" : $"{from.Year} · {text}";
    }

    public static string Kind(string kind) => kind switch { MyDay.Work => "Work day", MyDay.Leave => "Leave recommended", _ => "Day off" };
}
