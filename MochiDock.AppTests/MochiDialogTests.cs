using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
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

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [Fact]
    public void TheDockStaysBehindItsOwnPopUp() => wpf.Run(() =>
    {
        static Window Off() => new() { WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Left = -20000, Top = -20000, Width = 200, Height = 200 };
        static bool Below(Window lower, Window upper)
        {
            IntPtr target = new WindowInteropHelper(lower).Handle;
            for (var next = new WindowInteropHelper(upper).Handle; next != IntPtr.Zero; next = GetWindow(next, 2))
                if (next == target) return true;
            return false;
        }
        Window popup = Off(), dock = Off();
        void RaiseDock(Window? open) => SetWindowPos(new WindowInteropHelper(dock).Handle, MochiDialog.InsertAfter(open), 0, 0, 0, 0, 0x0013);
        try
        {
            dock.Show();
            popup.Show();
            RaiseDock(null);
            Assert.True(Below(popup, dock));   // no pop-up known: the dock takes the top
            RaiseDock(popup);
            Assert.True(Below(dock, popup));
            RaiseDock(popup);
            Assert.True(Below(dock, popup));
            popup.Hide();
            Assert.Equal(new IntPtr(-1), MochiDialog.InsertAfter(popup));
        }
        finally { popup.Close(); dock.Close(); }
    });

    [Fact]
    public void ALongPopUpKeepsToTheRoomUnderTheDock()
    {
        var area = new Rect(0, 0, 1920, 1040);
        Assert.Equal(540, MochiDialog.MaxHeightUnder(500, area));
        Assert.Equal(1040, MochiDialog.MaxHeightUnder(800, area));   // too little room: over the dock
        Assert.Equal(1040, MochiDialog.MaxHeightUnder(-10, area));
    }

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
