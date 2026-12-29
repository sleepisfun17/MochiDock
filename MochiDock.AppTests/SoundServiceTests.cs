using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Settings;
using MochiDock.Views.Settings.Sections;

namespace MochiDock.AppTests;

/// <summary>A test run must be silent: its process has its own volume in the Windows mixer, so a pop here plays at 100%.</summary>
[Collection(WpfCollection.Name)]
public sealed class SoundServiceTests(WpfFixture wpf)
{
    [Fact]
    public void OnlyTheRunningAppMakesASound() => wpf.Run(() =>
    {
        bool before = SoundService.Enabled;
        SoundService.Enabled = true;
        try { Assert.False(SoundService.CanPlay); }
        finally { SoundService.Enabled = before; }
    });

    [Fact]
    public void TheVolumeIsFullByDefaultClampedAndStaysOnThisPc()
    {
        Assert.Equal(100, System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}")!.NotificationVolume);
        Assert.Contains(nameof(AppSettings.NotificationVolume), LinkGroups.StayHere);
        int before = SoundService.Volume;
        try
        {
            SoundService.Volume = 250;
            Assert.Equal(100, SoundService.Volume);
            SoundService.Volume = -5;
            Assert.Equal(0, SoundService.Volume);
        }
        finally { SoundService.Volume = before; }
    }

    [Fact]
    public void TheSliderShowsTheSavedVolumeAndNeedsTheSounds() => wpf.Run(() =>
    {
        AppResources.Load();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (bool on in new[] { true, false })
        {
            var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
            typeof(MainViewModel).GetField("_settings", Private)!.SetValue(model, new AppSettings { EnableSounds = on, NotificationVolume = 35 });
            var view = new NotificationsSectionView { DataContext = model };
            typeof(NotificationsSectionView).GetMethod("LoadFromSettings", Private)!.Invoke(view, null);
            view.Measure(new System.Windows.Size(700, 4000));
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            Assert.Equal(35, ((Slider)view.FindName("NotificationVolumeSlider")).Value);
            Assert.Equal("35%", ((TextBlock)view.FindName("NotificationVolumeText")).Text);
            Assert.Equal(on, ((SettingRow)view.FindName("NotificationVolumeRow")).IsEnabled);
        }
    });
}
