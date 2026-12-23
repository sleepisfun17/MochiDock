using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MochiDock.Views.Cards;

/// <summary>Asks for a short name in a small popup under a control. Enter accepts; Escape or a click elsewhere cancels.</summary>
internal static class NamePrompt
{
    /// <param name="accept">Gets the trimmed name; it can be empty.</param>
    public static void Show(FrameworkElement anchor, string label, string initial, int maxLength, Action<string> accept)
    {
        var box = new System.Windows.Controls.TextBox { Text = initial, MaxLength = maxLength, MinWidth = 120, Margin = new Thickness(6) };
        if (anchor.TryFindResource("ModernDarkTextBox") is Style boxStyle) box.Style = boxStyle;
        var chrome = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = box };
        chrome.SetResourceReference(Border.BackgroundProperty, "IslandSubCardBackgroundBrush");
        chrome.SetResourceReference(Border.BorderBrushProperty, "IslandSubCardBorderBrush");
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = chrome };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        box.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            popup.IsOpen = false;
            if (e.Key == Key.Enter) accept(box.Text.Trim());
        };
        popup.IsOpen = true;
        box.Focus();
        box.SelectAll();
    }
}
