using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using MochiDock.Core;

namespace MochiDock.Views.Cards;

/// <summary>
/// Holiday names with a small drawn flag in front. Windows' emoji font has no country flags, so 🇯🇵 and 🇮🇩 would show as the
/// letters "JP" and "ID"; the flags are drawn instead. Their colours are the flags' own, the one place hex colours are used on
/// purpose; a thin theme border keeps the white parts visible on light themes.
/// </summary>
public static class HolidayLabel
{
    private const double FlagWidth = 15, FlagHeight = 10;
    private static readonly Brush JapanRed = Frozen(Color.FromRgb(0xBC, 0x00, 0x2D));
    private static readonly Brush IndonesiaRed = Frozen(Color.FromRgb(0xCE, 0x11, 0x26));
    private static readonly Brush FlagWhite = Frozen(Colors.White);

    /// <summary>The holiday's name as shown: local name, then the English one in brackets when there is one.</summary>
    public static string Name(HolidayItem holiday) =>
        holiday.NameLocal + (string.IsNullOrEmpty(holiday.NameEn) ? "" : $" ({holiday.NameEn})");

    /// <summary>
    /// Fills <paramref name="target"/> with each holiday's flag and name, separated by " · " on one line or one per line.
    /// </summary>
    public static void Fill(TextBlock target, IEnumerable<HolidayItem> holidays, bool onePerLine)
    {
        target.Inlines.Clear();
        bool first = true;
        foreach (var holiday in holidays)
        {
            if (!first) target.Inlines.Add(onePerLine ? new LineBreak() : new Run(" · "));
            first = false;
            target.Inlines.Add(new InlineUIContainer(Flag(holiday.Country)) { BaselineAlignment = BaselineAlignment.Center });
            target.Inlines.Add(new Run(" " + Name(holiday)));
        }
    }

    /// <summary>Puts the user's own day in front of the holidays.</summary>
    public static void Prepend(TextBlock target, string text)
    {
        if (target.Inlines.FirstInline is { } first) target.Inlines.InsertBefore(first, new Run(text + " · "));
        else target.Inlines.Add(new Run(text));
    }

    /// <summary>A tooltip listing the holidays, one per line, each with its flag.</summary>
    public static TextBlock ToolTip(IEnumerable<HolidayItem> holidays)
    {
        var text = new TextBlock();
        Fill(text, holidays, onePerLine: true);
        return text;
    }

    /// <summary>The drawn flag for a holiday's country ("jp" or "id"); another country gets a plain theme-coloured chip.</summary>
    public static FrameworkElement Flag(string country)
    {
        var face = new Grid { Width = FlagWidth, Height = FlagHeight, ClipToBounds = true };
        string name;
        switch (country)
        {
            case "jp":
                name = "Japan";
                face.Children.Add(new Rectangle { Fill = FlagWhite });
                face.Children.Add(new Ellipse { Fill = JapanRed, Width = FlagHeight * 0.6, Height = FlagHeight * 0.6 });
                break;
            case "id":
                name = "Indonesia";
                face.RowDefinitions.Add(new RowDefinition());
                face.RowDefinitions.Add(new RowDefinition());
                var red = new Rectangle { Fill = IndonesiaRed };
                var white = new Rectangle { Fill = FlagWhite };
                Grid.SetRow(white, 1);
                face.Children.Add(red);
                face.Children.Add(white);
                break;
            default:
                name = country.ToUpperInvariant();
                var chip = new Rectangle();
                chip.SetResourceReference(Shape.FillProperty, "IslandMutedInkBrush");
                face.Children.Add(chip);
                break;
        }

        var flag = new Border { Child = face, BorderThickness = new Thickness(0.75), CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Center };
        flag.SetResourceReference(Border.BorderBrushProperty, "IslandSubCardBorderBrush");
        System.Windows.Automation.AutomationProperties.SetName(flag, name);
        return flag;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
