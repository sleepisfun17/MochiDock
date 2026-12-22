using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.Views;

namespace MochiDock.AppTests;

/// <summary>The command box and the clipboard picker. The windows are laid out but never shown.</summary>
[Collection(WpfCollection.Name)]
public sealed class QuickBoxTests(WpfFixture wpf)
{
    private static readonly CommandContext Context = new(new DateTime(2026, 12, 22, 9, 0, 0), true, true, true,
        new Dictionary<string, decimal> { ["USD/IDR"] = 16000m, ["USD/JPY"] = 160m });

    private static QuickBoxWindow Box(string? placeholder, string theme = ThemePolicy.Default)
    {
        AppResources.Load();
        return new QuickBoxWindow("Paste from the clipboard history", placeholder, theme, hideFromCapture: false);
    }

    private static Size Lay(QuickBoxWindow box, string name)
    {
        var root = (Grid)box.Content;
        var size = new Size();
        for (int pass = 0; pass < 2; pass++)   // the rows are made in the first one
        {
            root.InvalidateMeasure();
            root.Measure(new Size(588, double.PositiveInfinity));
            size = new Size(588, root.DesiredSize.Height);
            root.Arrange(new Rect(size));
            box.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            root.UpdateLayout();
        }
        CardPicture.Save(root, size.Width, size.Height, name);
        return size;
    }

    private static void ShowCommand(QuickBoxWindow box, string text)
    {
        ((TextBox)box.FindName("Input")).Text = text;
        var reading = CommandInput.Read(text, Context);
        box.Show(reading.Options.Select(o => new QuickBoxRow(o.Text, o.Action, o)), reading.Hint);
    }

    public static TheoryData<string> Themes => new(ThemePolicy.Default, "Matcha", "Hojicha", "KuroNight", "Penguin");

    [Theory, MemberData(nameof(Themes))]
    public void TheCommandBoxShowsWhatEnterWillDo(string theme) => wpf.Run(() =>
    {
        var box = Box("Timer, task, amount, calculation or setting", theme);
        ShowCommand(box, "");
        double empty = Lay(box, $"command-{theme}-empty").Height;
        ShowCommand(box, "Review the very long report about the third quarter with everybody from the design team in 30 min");
        Assert.True(Lay(box, $"command-{theme}-task").Height > empty);
        Assert.Equal(2, box.Rows.Count);
        Assert.Equal(0, ((ListBox)box.FindName("List")).SelectedIndex);
        // A long task is trimmed and never pushes the action out of the box.
        var actions = CardPicture.Descendants((DependencyObject)box.Content).OfType<TextBlock>().Where(t => t.Text is "Today 09:30 · Add task" or "Start timer").ToList();
        Assert.Equal(2, actions.Count);
        Assert.All(actions, a => Assert.InRange(a.TranslatePoint(new Point(a.ActualWidth, 0), (UIElement)box.Content).X, 500, 562));
        box.Close();
    });

    [Fact]
    public void ArrowKeysAndEnterTakeTheChosenRowAndAProblemKeepsTheBoxOpen() => wpf.Run(() =>
    {
        var box = Box("Type");
        ShowCommand(box, "tea 4 min");
        var taken = new List<CommandKind>();
        string? problem = "6 timers are the most";
        bool closed = false;
        box.Closed += (_, _) => closed = true;
        box.Take = row => { taken.Add(((CommandOption)row.Item).Kind); return problem; };

        Assert.False(box.Press(Key.D2, ModifierKeys.None));   // digits are typed, they do not choose here
        Assert.True(box.Press(Key.Enter, ModifierKeys.None));
        Assert.Equal(problem, ((TextBlock)box.FindName("Hint")).Text);
        Assert.False(closed);
        problem = null;
        box.Press(Key.Down, ModifierKeys.None);
        box.Press(Key.Enter, ModifierKeys.None);
        Assert.Equal([CommandKind.Timer, CommandKind.Task], taken);
        Assert.True(closed);
    });

    [Fact]
    public void EnterWithNothingToDoLeavesTheBoxOpen() => wpf.Run(() =>
    {
        var box = Box("Type");
        ShowCommand(box, "");
        box.Take = _ => throw new InvalidOperationException();
        bool closed = false;
        box.Closed += (_, _) => closed = true;
        box.Press(Key.Enter, ModifierKeys.None);
        box.Press(Key.Up, ModifierKeys.None);
        Assert.False(closed);
        box.Press(Key.Escape, ModifierKeys.None);
        Assert.True(closed);
    });

    [Theory, MemberData(nameof(Themes))]
    public void ThePickerListsNewestThenPinnedAndANumberTakesARow(string theme) => wpf.Run(() =>
    {
        var history = Enumerable.Range(1, 14).Select(i => new ClipboardHistoryItem
        {
            Text = i switch { 1 => "hello@example.test", 4 => "https://example.test/a/very/long/link/that/does/not/fit/in/one/row/of/the/box/at/all/so/it/is/cut", _ => $"Copied text {i}" },
            IsPinned = i <= 2
        }).ToList();
        var box = Box(null, theme);
        box.Show(MainWindow.QuickBoxRows(history), "1–9, or ↑ ↓ and Enter, to paste · Esc to close");
        Assert.InRange(Lay(box, $"picker-{theme}").Height, 300, 460);   // the rest scrolls
        Assert.Equal(["Copied text 3", "1"], [box.Rows[0].Text, box.Rows[0].Number]);
        Assert.Equal(["hello@example.test", "8", "Pinned"], [box.Rows[7].Text, box.Rows[7].Number, box.Rows[7].Action]);
        Assert.Equal("", box.Rows[9].Number);
        ClipboardHistoryItem? taken = null;
        box.Take = row => { taken = (ClipboardHistoryItem)row.Item; return null; };
        Assert.True(box.Press(Key.NumPad8, ModifierKeys.None));
        Assert.Same(history[0], taken);
    });

    [Fact]
    public async Task NothingIsPressedWithoutAWindowToPasteInto() => Assert.False(await ForegroundApp.PasteAsync(IntPtr.Zero));
}
