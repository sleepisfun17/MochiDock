using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Settings.Sections;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class OutlookSwitchTests(WpfFixture wpf)
{
    // Never touches the real Outlook: only the starts and stops are counted.
    private sealed class FakeOutlook : OutlookMailService
    {
        public List<string> Calls { get; } = [];
        internal override void Connect() => Calls.Add("connect");
        internal override void Disconnect() => Calls.Add("disconnect");
    }

    [Fact]
    public async Task OutlookIsOnlyConnectedWhileItIsWatched()
    {
        var off = new FakeOutlook { Enabled = false };
        off.Start();
        off.Stop();
        Assert.Empty(off.Calls);
        Assert.False(off.IsAvailable);
        Assert.Null(off.Problem);
        Assert.False(off.CanMarkAsRead(new EmailNotification()));

        var outlook = new FakeOutlook();
        await outlook.UpdateEnabled(false);
        await outlook.UpdateEnabled(true);
        Assert.Empty(outlook.Calls);   // not started yet
        outlook.Start();
        await outlook.UpdateEnabled(false);
        outlook.Start();               // Check again must not bring it back
        Assert.Equal(["connect", "disconnect"], outlook.Calls);
        await outlook.UpdateEnabled(true);
        await outlook.UpdateEnabled(true);
        outlook.Stop();
        await outlook.UpdateEnabled(false);
        await outlook.UpdateEnabled(true);   // the app is closing: nothing starts again
        Assert.Equal(["connect", "disconnect", "connect", "disconnect"], outlook.Calls);
    }

    [Fact]
    public void ItIsOnByDefaultAndStaysOnThisPc()
    {
        Assert.True(new AppSettings().EnableOutlookMail);
        Assert.Contains(nameof(AppSettings.EnableOutlookMail), LinkGroups.StayHere);
    }

    [Fact]
    public void TheFolderRowsShowOnlyWhileOutlookIsWatched() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { ThemePolicy.Matcha, ThemePolicy.Default })
            foreach (bool on in new[] { true, false })
            {
                ThemeService.ApplyTheme(new Window(), theme);
                const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
                var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
                typeof(MainViewModel).GetField("_settings", Private)!.SetValue(model, new AppSettings { EnableOutlookMail = on, OutlookOnlyListedFolders = true });
                var view = new EmailSectionView { DataContext = model };
                typeof(EmailSectionView).GetMethod("LoadFromSettings", Private)!.Invoke(view, null);
                foreach (var part in ((StackPanel)view.Content).Children.OfType<Expander>()) part.IsExpanded = true;
                var frame = new Border { Child = view, Width = 640, Padding = new Thickness(14) };
                frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
                frame.Measure(new Size(640, double.PositiveInfinity));
                frame.Arrange(new Rect(0, 0, 640, frame.DesiredSize.Height));
                frame.UpdateLayout();
                CardPicture.Save(frame, 640, frame.ActualHeight, $"outlook-{(on ? "on" : "off")}-{theme}");

                Assert.Equal(on, ((CheckBox)view.FindName("WatchOutlookCheck")).IsChecked);
                Assert.Equal(on ? Visibility.Visible : Visibility.Collapsed, ((FrameworkElement)view.FindName("OutlookFolderRows")).Visibility);
            }
    });
}
