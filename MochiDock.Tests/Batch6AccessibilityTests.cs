using System.IO;
using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class Batch6AccessibilityTests
{
    [Fact]
    public void FormatDayAutomationNameIncludesDateStateAndCounts()
    {
        var day = new DateTime(2026, 11, 10);
        string label = AgendaLogic.FormatDayAutomationName(day, isToday: true, isSelected: true, holidayCount: 1, eventCount: 2, hasTask: true);
        Assert.Contains("Today", label);
        Assert.Contains("Selected", label);
        Assert.Contains("1 holiday", label);
        Assert.Contains("2 events", label);
        Assert.Contains("Has due task", label);

        string plain = AgendaLogic.FormatDayAutomationName(day, isToday: false, isSelected: false, holidayCount: 0, eventCount: 0, hasTask: false);
        Assert.DoesNotContain("Today", plain);
        Assert.DoesNotContain("Selected", plain);
    }

    [Fact]
    public void WhatsAppRowsAndTrayOpenPathsProvideKeyboardSupport()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj")))
            dir = dir.Parent;
        string root = dir!.FullName;

        string waXaml = File.ReadAllText(Path.Combine(root, "MochiDock", "Views", "Cards", "WhatsAppCardView.xaml"));
        Assert.Contains("Focusable=\"True\"", waXaml);
        Assert.Contains("KeyboardNavigation.IsTabStop=\"True\"", waXaml);
        Assert.Contains("KeyDown=\"HistoryItem_KeyDown\"", waXaml);

        string trayCs = File.ReadAllText(Path.Combine(root, "MochiDock", "MainWindow.TrayMenu.cs"));
        Assert.Contains("ActivateForKeyboard()", trayCs);
    }

    [Fact]
    public void HeaderTabIconContentControlsAreNotTabStops()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj")))
            dir = dir.Parent;
        string root = dir!.FullName;

        string mainXaml = File.ReadAllText(Path.Combine(root, "MochiDock", "MainWindow.xaml"));
        int start = mainXaml.IndexOf("x:Name=\"HeaderTabsPanel\"", StringComparison.Ordinal);
        int end = mainXaml.IndexOf("<!-- Live date and time", start, StringComparison.Ordinal);
        Assert.True(start > 0 && end > start);

        string headerSection = mainXaml[start..end];
        var matches = System.Text.RegularExpressions.Regex.Matches(headerSection, @"<ContentControl\b[^>]*>");
        Assert.True(matches.Count >= 18);
        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            Assert.Contains("Focusable=\"False\"", m.Value);
            Assert.Contains("IsTabStop=\"False\"", m.Value);
        }
    }
}
