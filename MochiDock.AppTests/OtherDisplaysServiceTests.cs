using System.IO;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views.Settings.Sections;

namespace MochiDock.AppTests;

/// <summary>The other displays of the privacy screen: the order of the jobs, the file for the next start, the row in Settings and the Email button's words.</summary>
[Collection(WpfCollection.Name)]
public sealed class OtherDisplaysServiceTests(WpfFixture wpf) : IDisposable
{
    /// <summary>A made-up monitor; no test may reach a real one.</summary>
    private sealed class Fake : IDisplayCommands
    {
        public volatile uint Level = 70;
        public volatile bool On = true;
        public IReadOnlyList<string> Others() => ["a"];
        public uint? Brightness(string id) => On ? Level : null;
        public bool SetBrightness(string id, uint value) { Level = value; return true; }
        public bool? IsOn(string id) => On;
        public bool SetPower(string id, bool on) { On = on; return true; }
    }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "mochidock-displays-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_folder, "privacy-displays.json");
    private OtherDisplaysService Service(Fake fake, double testSeconds = 0.05) => new(fake, FilePath, () => 2, TimeSpan.FromSeconds(testSeconds));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    [Fact]
    public void LockAndExitPutsEverythingBack()
    {
        var fake = new Fake();
        var service = Service(fake);
        service.Lock(OtherDisplaysMode.Off);
        Assert.True(SpinWait.SpinUntil(() => !fake.On, 5000));
        Assert.True(File.Exists(FilePath));
        service.Dispose();
        Assert.True(fake.On);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void TheNextStartFinishesWhatACrashLeft()
    {
        var fake = new Fake();
        Service(fake).Lock(OtherDisplaysMode.Dim);   // never unlocked
        Assert.True(SpinWait.SpinUntil(() => fake.Level == 0, 5000));
        using var next = Service(fake);
        next.RestoreLeftOver();
        Assert.True(SpinWait.SpinUntil(() => fake.Level == 70 && !File.Exists(FilePath), 5000));
    }

    [Fact]
    public async Task LockingEndsATestAndKeepsTheDisplayOff()
    {
        var fake = new Fake();
        using var service = Service(fake, testSeconds: 60);
        var test = service.TestAsync(OtherDisplaysMode.Off);
        Assert.True(SpinWait.SpinUntil(() => !fake.On, 5000));
        service.Lock(OtherDisplaysMode.Off);
        Assert.Equal("1 switched off.", await test.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(SpinWait.SpinUntil(() => !fake.On, 5000));
    }

    [Fact]
    public async Task ATestPutsTheDisplayBack()
    {
        var fake = new Fake();
        using var service = Service(fake);
        Assert.Equal("1 dimmed.", await service.TestAsync(OtherDisplaysMode.Dim));
        Assert.Equal(70u, fake.Level);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void TheRowOffersATestOnlyWhenItDoesMoreThanBlack() => wpf.Run(() =>
    {
        foreach (string theme in new[] { ThemePolicy.Matcha, ThemePolicy.Default })
        foreach (string mode in new[] { "Black", "Dim", "Off" })
        {
            AppResources.Load();
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MochiDock;component/Views/Settings/SettingsResources.xaml", UriKind.Relative) });
            ThemeService.ApplyTheme(new Window(), ThemePolicy.KuroNight);   // a theme already in use is not applied again to fresh resources
            ThemeService.ApplyTheme(new Window(), theme);
            var view = new PrivacySectionView();
            view.ShowOtherDisplays(OtherDisplays.ParseMode(mode));
            CardPicture.Render(view, 760, $"privacy-others-{mode}-{theme}");
            Assert.Equal(mode, ((ComboBoxItem)((ComboBox)view.FindName("OtherDisplaysCombo")).SelectedItem).Tag);
            Assert.Equal(mode == "Black" ? Visibility.Collapsed : Visibility.Visible, ((Button)view.FindName("OtherDisplaysTestButton")).Visibility);
        }
    });
}
