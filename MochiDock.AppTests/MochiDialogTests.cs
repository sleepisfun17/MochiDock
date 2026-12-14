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

    static (Button Confirm, Button Cancel) Buttons(DialogSpec spec)
    {
        var window = new MochiDialogWindow(spec);
        return ((Button)window.FindName("ConfirmButton"), (Button)window.FindName("CancelButton"));
    }
}
