using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;

namespace MochiDock.Views.Cards;

/// <summary>Draws the Today card's hover cards (event/task details and the day schedule) with theme resources, as ToolTip content.</summary>
public static class ScheduleCardViews
{
    private const double CardMinWidth = 210, CardMaxWidth = 290;

    private static TextBlock Text(string text, double size, string brushKey, string weightKey, bool wrap = true, int maxLines = 0)
    {
        var tb = new TextBlock { Text = text, FontSize = size, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap };
        if (!wrap) tb.TextTrimming = TextTrimming.CharacterEllipsis;
        if (maxLines > 0) { tb.TextTrimming = TextTrimming.CharacterEllipsis; tb.MaxHeight = size * 1.4 * maxLines; }
        tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        tb.SetResourceReference(TextBlock.FontFamilyProperty, "IslandUiFont");
        tb.SetResourceReference(TextBlock.FontWeightProperty, weightKey);
        return tb;
    }

    private static Border Divider()
    {
        var line = new Border { Height = 1, Opacity = 0.5, Margin = new Thickness(0, 7, 0, 7) };
        line.SetResourceReference(Border.BackgroundProperty, "IslandSubCardBorderBrush");
        return line;
    }

    private static StackPanel Root() => new() { MinWidth = CardMinWidth, MaxWidth = CardMaxWidth };

    /// <summary>The card for one event or task: full title, a status line, then aligned detail lines.</summary>
    public static FrameworkElement Build(ScheduleCard card)
    {
        var root = Root();
        var title = Text(card.Title, 13.5, "IslandInkBrush", "IslandHeadingWeight");
        root.Children.Add(title);

        if (card.Status.Length > 0)
        {
            var status = Text(card.Status, 11.5, card.StatusIsAlert ? "IslandRedBrush" : "IslandAccentBrush", "IslandSmallLabelWeight");
            status.Margin = new Thickness(0, 3, 0, 0);
            root.Children.Add(status);
        }

        if (card.Lines.Count > 0)
        {
            root.Children.Add(Divider());
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < card.Lines.Count; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = Text(card.Lines[i].Label, 11.5, "IslandMutedInkBrush", "IslandBodyWeight", wrap: false);
                label.Margin = new Thickness(0, 1.5, 16, 1.5);
                label.VerticalAlignment = VerticalAlignment.Top;
                var value = Text(card.Lines[i].Value, 11.5, "IslandInkBrush", "IslandSmallLabelWeight");
                value.Margin = new Thickness(0, 1.5, 0, 1.5);
                value.TextAlignment = TextAlignment.Right;
                value.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
                Grid.SetRow(label, i);
                Grid.SetRow(value, i);
                Grid.SetColumn(value, 1);
                grid.Children.Add(label);
                grid.Children.Add(value);
            }
            root.Children.Add(grid);
        }

        if (card.Note.Length > 0)
        {
            root.Children.Add(Divider());
            root.Children.Add(Text(card.Note, 11.5, "IslandInkBrush", "IslandBodyWeight", maxLines: 10));
        }

        if (card.Hint.Length > 0)
        {
            root.Children.Add(Divider());
            root.Children.Add(Text(card.Hint, 10.5, "IslandMutedInkBrush", "IslandBodyWeight"));
        }
        return root;
    }

    /// <summary>The card for one calendar day: date, notes, then the schedule lines.</summary>
    public static FrameworkElement BuildDay(ScheduleDayCard card)
    {
        var root = Root();
        root.Children.Add(Text(card.Title, 13, "IslandInkBrush", "IslandHeadingWeight"));

        foreach (string note in card.Notes)
        {
            var tb = Text(note, 11, "IslandMutedInkBrush", "IslandBodyWeight");
            tb.Margin = new Thickness(0, 2, 0, 0);
            root.Children.Add(tb);
        }

        if (card.Items.Count > 0)
        {
            root.Children.Add(Divider());
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < card.Items.Count; i++)
            {
                var item = card.Items[i];
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var time = Text(item.Label, 11.5, item.IsTask ? "IslandAccentBrush" : "IslandMutedInkBrush", "IslandSmallLabelWeight", wrap: false);
                time.Margin = new Thickness(0, 1.5, 6, 1.5);
                time.VerticalAlignment = VerticalAlignment.Top;
                var title = Text(item.Title, 11.5, "IslandInkBrush", "IslandBodyWeight", maxLines: 2);
                title.Margin = new Thickness(0, 1.5, 0, 1.5);
                Grid.SetRow(time, i);
                Grid.SetRow(title, i);
                Grid.SetColumn(title, 1);
                grid.Children.Add(time);
                grid.Children.Add(title);
            }
            root.Children.Add(grid);
        }

        if (card.More > 0)
        {
            var more = Text($"+{card.More} more", 11, "IslandMutedInkBrush", "IslandSmallLabelWeight");
            more.Margin = new Thickness(0, 3, 0, 0);
            root.Children.Add(more);
        }
        return root;
    }
}
