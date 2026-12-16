using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Views.Cards;
using Xunit;
using CheckBox = System.Windows.Controls.CheckBox;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class QuickSettingsAndGameIconTests(WpfFixture wpf)
{
    [Fact]
    public void CustomIconsSurviveASettingsReload()
    {
        var saved = new AppSettings { RiotValorantIconPath = @"D:\icons\v.png" };
        saved.GameShortcuts.Add(new GameShortcut { Name = "A", Path = @"D:\Games\a.exe", IconPath = @"D:\icons\a.png" });

        var loaded = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(saved))!;
        loaded.Normalize();

        Assert.Equal(@"D:\icons\a.png", Assert.Single(loaded.GameShortcuts).IconPath);
        Assert.Equal(@"D:\icons\v.png", loaded.RiotValorantIconPath);
    }

    [Fact]
    public void TheQuickSettingsCardOffersTheNewChoicesAndNoSecondPinSwitch() => wpf.Run(() =>
    {
        AppResources.Load();
        var view = new SettingsCardView();
        var labels = new List<string>();
        var stack = new Stack<object>();
        stack.Push(view);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node is CheckBox { Content: string box }) labels.Add(box);
            if (node is TextBlock text) labels.Add(text.Text);
            if (node is DependencyObject d)
                foreach (var child in LogicalTreeHelper.GetChildren(d)) stack.Push(child);
        }

        Assert.Contains("Display", labels);
        Assert.Contains("Resolution", labels);
        Assert.Contains("Desktop companion", labels);
        Assert.Contains("Pin stats to capsule", labels);
        Assert.DoesNotContain("Pin dock open", labels);
    });
}
