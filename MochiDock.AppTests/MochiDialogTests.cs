using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class MochiDialogTests(WpfFixture wpf)
{
    [Fact]
    public void EnterAndEscape_FollowTheSpec() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { ThemePolicy.Matcha, ThemePolicy.Default })
        {
            ThemeService.ApplyTheme(new Window(), theme);

            var update = Buttons(new DialogSpec("Title", "Message", "Update now", "Not now", List: ["One"]));
            Assert.True(update.Confirm.IsDefault);
            Assert.True(update.Cancel.IsCancel);

            var destructive = Buttons(new DialogSpec("Title", "Message", "Reset", "Cancel", DefaultCancel: true));
            Assert.False(destructive.Confirm.IsDefault);
            Assert.True(destructive.Cancel.IsDefault);

            var notice = Buttons(new DialogSpec("Title", "Message"));
            Assert.Equal(Visibility.Collapsed, notice.Cancel.Visibility);
            Assert.True(notice.Confirm.IsDefault);
            Assert.True(notice.Confirm.IsCancel);
        }
    });

    [Fact]
    public void ReleaseNotesGrowTheUpdateWindowUntilTheScreenIsFull() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { ThemePolicy.Matcha, ThemePolicy.Default })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var few = Lay(Update(theme, 1, 3), 900, $"update-few-{theme}");
            var many = Lay(Update(theme, 1, 9), 900, $"update-many-{theme}");
            var tooMany = Lay(Update(theme, 4, 9), 900, $"update-too-many-{theme}");

            Assert.True(few.Height < many.Height, $"{few.Height} < {many.Height}");
            Assert.Equal(0, few.Scrolls);
            Assert.Equal(0, many.Scrolls);
            Assert.True(few.Width < many.Width);
            Assert.InRange(tooMany.Height, many.Height, 900);
            Assert.True(tooMany.Scrolls > 0);
            // Both buttons are inside the window however long the list is.
            Assert.All(new[] { few, many, tooMany }, w => Assert.InRange(w.ButtonsEnd, 1, w.Height));
        }

        // Other messages keep their fixed list height.
        var plain = Lay(new MochiDialogWindow(new DialogSpec("Title", "Message", List: Enumerable.Repeat("One line", 40).ToList())), 900, "dialog-plain");
        Assert.True(plain.Scrolls > 0);
        Assert.InRange(plain.Height, 1, 400);
    });

    static MochiDialogWindow Update(string theme, int releases, int changes) => new(new DialogSpec("Update to MochiDock 0.24.0?",
        "MochiDock closes for about 20 seconds while the update installs, then starts again.", "Update now", "Not now",
        ListTitle: "What's new", Note: "Your settings are kept.",
        Releases: Enumerable.Range(0, releases).Select(r => new ReleaseNotes($"0.{24 - r}.0", null, Enumerable.Range(0, changes)
            .Select(c => new ReleaseChange(c < 5 ? "Added" : "Fixed", c % 3 == 2 ? "" : "Currency converter",
                "type an amount in the FX rates card and see it in the other currencies of your pairs, with the market rates already loaded.")).ToList())).ToList()));

    // The window itself is never shown: its content is laid out the way SizeToContent does it, with the height limit of a small screen.
    static (double Width, double Height, double Scrolls, double ButtonsEnd) Lay(MochiDialogWindow window, double screen, string name)
    {
        var card = (FrameworkElement)window.Content;
        double width = window.Width;
        window.Content = null;
        card.Resources.MergedDictionaries.Add(window.Resources);
        card.Measure(new Size(width, screen));
        card.Arrange(new Rect(0, 0, width, card.DesiredSize.Height));
        card.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        card.UpdateLayout();
        CardPicture.Save(card, width, card.DesiredSize.Height, name);
        var scroller = CardPicture.Descendants(card).OfType<ScrollViewer>().First();
        var confirm = CardPicture.Descendants(card).OfType<Button>().Last();
        return (width, card.DesiredSize.Height, scroller.ScrollableHeight, confirm.TranslatePoint(new Point(0, confirm.ActualHeight), card).Y);
    }

    static (Button Confirm, Button Cancel) Buttons(DialogSpec spec)
    {
        var window = new MochiDialogWindow(spec);
        return ((Button)window.FindName("ConfirmButton"), (Button)window.FindName("CancelButton"));
    }
}
