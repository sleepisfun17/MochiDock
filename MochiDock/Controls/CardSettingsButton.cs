using System.Windows;
using System.Windows.Controls;

namespace MochiDock.Controls;

/// <summary>
/// Compact gear button placed in a card's header that deep-links directly to that card's Settings section.
/// </summary>
public sealed class CardSettingsButton : System.Windows.Controls.Button
{
    public string Section { get; set; } = "";

    public CardSettingsButton()
    {
        Width = 26;
        Height = 26;
        Padding = new Thickness(0);
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;
        SetResourceReference(StyleProperty, "IslandSecondaryButtonStyle");
        var icon = new ContentControl { Focusable = false, IsTabStop = false, Width = 13, Height = 13 };
        icon.SetResourceReference(ContentControl.ContentProperty, "NavGear");
        Content = icon;
        Click += (_, _) => App.OpenSettings(Section);
    }
}
