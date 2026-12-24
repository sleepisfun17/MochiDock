using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views.Settings.Sections;

namespace MochiDock.AppTests;

/// <summary>The steps for WhatsApp read sync are in the settings when a remote server is used, and only then.</summary>
[Collection(WpfCollection.Name)]
public sealed class ReadSyncGuideTests(WpfFixture wpf)
{
    [Theory, InlineData(ThemePolicy.Default), InlineData(ThemePolicy.Matcha)]
    public void TheStepsShowForARemoteServer(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var view = new WhatsAppSectionView();
        var mode = typeof(WhatsAppSectionView).GetMethod("UpdateModeVisibility", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var expander = (Expander)view.FindName("ServerExpander");
        var steps = (TextBlock)view.FindName("ReadSyncStepsText");
        var button = (Button)view.FindName("CopyServerCommandBtn");
        expander.IsExpanded = true;
        ((TextBlock)view.FindName("ReadSyncStatusText")).Text = ReadSyncStatusText.Build(null, null, 0, DateTime.UtcNow);
        var frame = new Border { Child = view, Width = 640, Padding = new Thickness(14) };
        frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
        void Layout()
        {
            frame.Measure(new Size(640, double.PositiveInfinity));
            frame.Arrange(new Rect(0, 0, 640, frame.DesiredSize.Height));
            frame.UpdateLayout();
        }

        mode.Invoke(view, [true]);
        Layout();
        Assert.True(steps.ActualHeight > 0 && button.ActualHeight > 0);
        CardPicture.Save(frame, 640, frame.ActualHeight, "readsync-" + theme);

        mode.Invoke(view, [false]);
        Layout();
        Assert.Equal(Visibility.Collapsed, steps.Visibility);
        Assert.False(((FrameworkElement)view.FindName("ReadSyncSetupRow")).Visibility == Visibility.Visible);
    });
}
