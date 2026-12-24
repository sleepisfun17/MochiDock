using System.IO;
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

/// <summary>Settings shared between PCs: every setting has a place, two PCs meet in one folder, and the settings page.</summary>
[Collection(WpfCollection.Name)]
public sealed class SettingsLinkTests(WpfFixture wpf)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static string NewFolder() => Directory.CreateDirectory(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>A new setting fails here until it is put in a group of LinkGroups or in the list of what stays on each PC.</summary>
    [Fact]
    public void EverySettingIsSharedOrStaysOnThisPc()
    {
        var settings = typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite).Select(p => p.Name).ToHashSet();
        var placed = LinkGroups.All.SelectMany(g => g.Keys).Concat(LinkGroups.StayHere).Concat(SettingsTransfer.LocalOnlyKeys).ToHashSet();
        Assert.True(settings.SetEquals(placed), "without a place: " + string.Join(", ", settings.Except(placed)) + "; no such setting: " + string.Join(", ", placed.Except(settings)));
    }

    [Fact]
    public void ValuesAreCheckedBeforeTheyAreTaken()
    {
        Assert.True(SettingsLink.Usable("CapsuleTheme", "\"Matcha\""));
        Assert.True(SettingsLink.Usable("Habits/1", """{"Id":"1","Name":"Water"}"""));
        Assert.True(SettingsLink.Usable("WhatsAppChatNames/1@g.us", "\"Family\""));
        Assert.False(SettingsLink.Usable("CapsuleTheme", "[1]"));
        Assert.False(SettingsLink.Usable("FocusMinutes", "\"long\""));
        Assert.False(SettingsLink.Usable("TaskbarBlockOrder", "{}"));

        var settings = new AppSettings { WeatherCity = "Osaka", ShowWeekTab = true };
        var all = SettingsLink.Values(new AppSettings { CapsuleTheme = "Matcha", TaskbarPrayerAlternateSeconds = 100000 }, LinkGroups.All.Select(g => g.Id));
        SettingsLink.Apply(settings, all);
        Assert.Equal(("Matcha", "Osaka", false), (settings.CapsuleTheme, settings.WeatherCity, settings.ShowWeekTab));
        Assert.True(settings.TaskbarPrayerAlternateSeconds < 100000);   // cleaned up as when settings are loaded
    }

    [Fact]
    public void TwoPcsMeetInAFolder()
    {
        string folder = NewFolder();
        string[] groups = [.. LinkGroups.All.Select(g => g.Id)];
        SettingsLink one = new("one", Path.Combine(NewFolder(), "state.json")), two = new("two", Path.Combine(NewFolder(), "state.json"));
        AppSettings a = new() { CapsuleTheme = "Matcha", WeatherCity = "Tokyo", Habits = [new() { Id = "1", Name = "Water" }] }, b = new() { WeatherCity = "Osaka" };

        void Sync(SettingsLink link, AppSettings settings, DateTimeOffset at)
        {
            var read = link.Read(folder);
            Assert.Equal("", read.Problem);
            var here = LinkGroups.Flatten(SettingsLink.Values(settings, groups));
            foreach (var group in groups.Except(link.State.Groups).ToList()) link.State.Join(group, here, read.Others, true, at);
            link.State.Observe(here, at);
            var changes = link.State.Merge(read.Others, SettingsLink.Usable, at);
            SettingsLink.Apply(settings, LinkGroups.Rebuild(SettingsLink.Values(settings, groups), changes));
            link.State.Applied(changes.Keys, LinkGroups.Flatten(SettingsLink.Values(settings, groups)));
            Assert.Equal("", link.Write(folder, link.Mine()));
        }

        Sync(one, a, Start);
        Sync(two, b, Start.AddMinutes(1));
        Assert.Equal(("Matcha", "Osaka", "Water"), (b.CapsuleTheme, b.WeatherCity, Assert.Single(b.Habits).Name));
        b.QuietHoursEnabled = true;
        b.Habits = [];
        Sync(two, b, Start.AddMinutes(2));
        Sync(one, a, Start.AddMinutes(3));
        Assert.True(a.QuietHoursEnabled);
        Assert.Empty(a.Habits);

        // Nothing is written again while nothing changes.
        Sync(two, b, Start.AddMinutes(4));
        var written = Directory.GetFiles(folder).Select(File.GetLastWriteTimeUtc).ToList();
        Sync(one, a, Start.AddMinutes(5)); Sync(two, b, Start.AddMinutes(5));
        Assert.Equal(written, Directory.GetFiles(folder).Select(File.GetLastWriteTimeUtc));
        string text = string.Concat(Directory.GetFiles(folder).Select(File.ReadAllText));
        foreach (var secret in new[] { "Tokyo", "Osaka", "PinHash", "WebhookToken" }) Assert.DoesNotContain(secret, text);

        // A half-written file is said, and so is a missing folder; leaving takes the file away.
        File.WriteAllText(Path.Combine(folder, LinkFile.FileName("three")), "{ \"Format\": \"Moch");
        Assert.NotEqual("", one.Read(folder).Problem);
        Assert.False(one.Read(Path.Combine(folder, "none")).Found);
        one.Remove(folder);
        Assert.False(File.Exists(Path.Combine(folder, LinkFile.FileName("one"))));
    }

    [Fact]
    public async Task WhatIsKnownSurvivesARestart()
    {
        string path = Path.Combine(NewFolder(), "state.json");
        var link = new SettingsLink("one", path);
        link.State.Join("look", LinkGroups.Flatten(SettingsLink.Values(new AppSettings { CapsuleTheme = "Matcha" }, ["look"])), [], true, Start);
        link.SaveState();
        await link.FlushAsync();
        var again = new SettingsLink("one", path);
        Assert.Equal(link.Mine().ToText(), again.Mine().ToText());
        Assert.Equal("\"Matcha\"", again.State.Values["CapsuleTheme"].Here);
    }

    [Theory, InlineData(ThemePolicy.Default), InlineData(ThemePolicy.Matcha)]
    public void ThePageShowsTheGroupsOnceThereIsAFolder(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var settings = new AppSettings();
        DataSectionView Show(string name, Action<DataSectionView>? change = null)
        {
            var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(MainViewModel).GetField("_settings", Private)!.SetValue(model, settings);
            typeof(MainViewModel).GetField("<SettingsLinkStatus>k__BackingField", Private)!.SetValue(model, "Linked with 1 other PC. Last change from another PC: 14:05.");
            var view = new DataSectionView { DataContext = model };
            ((Expander)view.FindName("StaysExpander")).IsExpanded = true;
            change?.Invoke(view);
            typeof(DataSectionView).GetMethod("ShowLink", Private)!.Invoke(view, null);
            var frame = new Border { Child = view, Width = 640, Padding = new Thickness(14) };
            frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
            frame.Measure(new Size(640, double.PositiveInfinity));
            frame.Arrange(new Rect(0, 0, 640, frame.DesiredSize.Height));
            frame.UpdateLayout();
            CardPicture.Save(frame, 640, frame.ActualHeight, $"link-{name}-{theme}");
            return view;
        }
        static List<string> Ticked(DataSectionView view) => ((IEnumerable<CheckBox>)typeof(DataSectionView)
            .GetProperty("LinkChecks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(view)!).Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToList();
        static bool Visible(DataSectionView view, string name) => ((FrameworkElement)view.FindName(name)).Visibility == Visibility.Visible;

        Assert.False(Visible(Show("off"), "LinkGroupsPanel"));

        settings.MyDaysFolder = @"C:\Shared\MochiDock";
        var choose = Show("choose");
        Assert.Equal(LinkGroups.All.Where(g => g.Default).Select(g => g.Id), Ticked(choose));   // every group has a row; the private ones are off
        Assert.True(Visible(choose, "LinkStartRow"));

        var ask = Show("ask", view =>
        {
            typeof(DataSectionView).GetField("_linkAsked", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(view, new[] { "look", "tabs" });
            ((TextBlock)view.FindName("LinkAskText")).Text = "Another PC already shares Look, Tabs. Which settings should all linked PCs use? Habits, tasks and other records from both sides are kept either way.";
        });
        Assert.True(Visible(ask, "LinkAskPanel"));
        Assert.False(Visible(ask, "LinkStartRow"));

        settings.LinkedGroups = ["look", "chats"];
        var linked = Show("linked");
        Assert.Equal(["look", "chats"], Ticked(linked));
        Assert.False(Visible(linked, "LinkStartRow"));
        Assert.StartsWith("Linked with 1", ((TextBlock)linked.FindName("LinkStatusText")).Text);
    });
}
