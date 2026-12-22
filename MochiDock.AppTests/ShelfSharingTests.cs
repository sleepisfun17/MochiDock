using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>Choosing which files of the shelf the phone may download. The server itself is tested in PhoneDropTests.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShelfSharingTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void OnlyChosenFilesAreOffered(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        string folder = Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var shelf = new FileShelfService();
        foreach (string name in new[] { "Invoice.pdf", "A very long name for a presentation that does not fit in one row of the card.pptx" })
        {
            File.WriteAllText(Path.Combine(folder, name), "x");
            shelf.AddFile(Path.Combine(folder, name));
        }
        var server = typeof(FileShelfService).GetField("_server", Private)!.GetValue(shelf)!;
        int Offered() => ((System.Collections.ICollection)server.GetType().GetField("_shared", Private)!.GetValue(server)!).Count;
        Assert.All(shelf.ShelfFiles, f => Assert.False(f.IsShared));
        Assert.Equal(0, Offered());

        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        typeof(MainViewModel).GetField("_fileShelfService", Private)!.SetValue(model, shelf);
        typeof(MainViewModel).GetField("_settings", Private)!.SetValue(model, new AppSettings());
        var card = new FileShelfCardView { DataContext = model };
        CardPicture.Render(card, 410 - 36, "shelf-none-" + theme);
        var button = CardPicture.Descendants(card).OfType<Button>().First(b => Equals(b.Content, "Send to phone"));
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        CardPicture.Render(card, 410 - 36, "shelf-shared-" + theme);
        Assert.Equal("✓ On phone page", button.Content);
        Assert.Equal(1, Offered());

        var text = new ClipboardHistoryItem { Text = "https://example.test/a-link-for-the-phone" };
        shelf.SetSharedTexts([text]);
        Assert.True(text.IsShared);
        card = new FileShelfCardView { DataContext = model };
        CardPicture.Render(card, 410 - 36, "shelf-text-" + theme);
        Assert.Contains(CardPicture.Descendants(card).OfType<TextBlock>(), t => t.Text.Contains("“https://example.test/a-link-for-the-phone”"));
        shelf.SetSharedTexts([]);
        Assert.False(text.IsShared);

        // The code is there only while the page is.
        var code = CardPicture.Descendants(card).OfType<MochiDock.Controls.QrCodeView>().Single();
        Assert.Equal(0, code.ActualWidth);
        server.GetType().GetProperty("Url")!.SetValue(server, "http://192.168.100.100:51234/#" + new string('7', 32) + "0123456789ABCDEF0123456789ABCDEF");
        server.GetType().GetProperty("IsRunning")!.SetValue(server, true);
        card = new FileShelfCardView { DataContext = model };
        CardPicture.Render(card, 410 - 36, "shelf-code-" + theme);
        code = CardPicture.Descendants(card).OfType<MochiDock.Controls.QrCodeView>().Single();
        Assert.InRange(code.ActualWidth, 98, 150);
        Assert.Equal(code.ActualWidth, code.ActualHeight);
        server.GetType().GetProperty("IsRunning")!.SetValue(server, false);

        model.RemoveShelfFile(shelf.ShelfFiles.Single(f => f.IsShared));
        Assert.Equal(0, Offered());
        model.ShareShelfFile(shelf.ShelfFiles[0], true);
        Assert.Equal(1, Offered());
        model.ClearShelfFiles();
        Assert.Equal(0, Offered());
    });
}
