using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Services;
using Xunit;
using ComboBox = System.Windows.Controls.ComboBox;
using Point = System.Windows.Point;

namespace MochiDock.AppTests;

/// <summary>Presses, drags and wheel turns on real controls in an off-screen window. The mouse itself is never moved.</summary>
[Collection(WpfCollection.Name)]
public sealed class InteractionFixesTests(WpfFixture wpf)
{
    private static void InWindow(FrameworkElement content, Action test)
    {
        AppResources.Load();
        var window = new Window
        {
            ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None,
            Left = -32000, Top = -32000, Width = 420, Height = 320, Content = content,
        };
        try { window.Show(); window.UpdateLayout(); test(); }
        finally { window.Close(); }
    }

    private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

    private static MouseButtonEventArgs Press() => new(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent };

    private static T Find<T>(DependencyObject root) where T : DependencyObject => All<T>(root).First();

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var inner in All<T>(child)) yield return inner;
        }
    }

    [Fact]
    public void PressOnTheTrackJumpsThereAndTheSameHoldDrags() => wpf.Run(() =>
    {
        AppResources.Load();
        var slider = new Slider { Style = (Style)Application.Current.FindResource("ModernDarkSlider"), Maximum = 100, Width = 300 };
        InWindow(slider, () =>
        {
            var track = (Track)slider.Template.FindName("PART_Track", slider);
            int started = 0;
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => started++));

            Assert.True(SliderDragAnywhere.BeginDrag(slider, track, new Point(track.ActualWidth / 2, track.ActualHeight / 2), Press()));

            Assert.InRange(slider.Value, 49, 51);
            Assert.True(track.Thumb.IsDragging);
            Assert.Equal(1, started);

            track.Thumb.RaiseEvent(new DragDeltaEventArgs(track.ActualWidth / 4, 0));
            Assert.True(slider.Value > 65, $"Dragging right moved the slider only to {slider.Value}.");

            track.Thumb.CancelDrag();
            Assert.False(track.Thumb.IsDragging);
        });
    });

    [Fact]
    public void AppVolumeListWaitsForTheDragToEnd() => wpf.Run(() =>
    {
        var mixer = new AppVolumeMixerControl { Width = 340, Height = 240 };
        InWindow(mixer, () =>
        {
            // No such app plays sound, so any refresh takes this row away.
            var row = new AppVolumeMixerControl.MixerRow("mochidock-test-app", "Test", 40, false, false, true, null, new Thickness(7));
            mixer.Rows.Insert(0, row);
            mixer.UpdateLayout();
            var slider = Find<Slider>(mixer);
            var track = (Track)slider.Template.FindName("PART_Track", slider);

            SliderDragAnywhere.BeginDrag(slider, track, new Point(track.ActualWidth * 0.75, 2), Press());
            Assert.True(mixer.IsDragging);
            mixer.RefreshRows();
            Assert.Contains(row, mixer.Rows);
            Assert.True(track.Thumb.IsDragging);

            track.Thumb.CancelDrag();
            Assert.False(mixer.IsDragging);
            Assert.DoesNotContain(row, mixer.Rows);
        });
    });

    [Fact]
    public void TheLevelBarMovesOnlyForTheAppThatPlays() => wpf.Run(() =>
    {
        var mixer = new AppVolumeMixerControl { Width = 340, Height = 240 };
        InWindow(mixer, () =>
        {
            mixer.Rows.Insert(0, new AppVolumeMixerControl.MixerRow("mochidock-test-quiet", "Quiet", 40, false, false, true, null, new Thickness(7)));
            mixer.Rows.Insert(0, new AppVolumeMixerControl.MixerRow("mochidock-test-loud", "Loud", 40, false, false, true, null, new Thickness(7)));
            mixer.ShowLevels(key => key == "mochidock-test-loud" ? 1f : 0f);
            mixer.UpdateLayout();
            double Bar(string key) => ((System.Windows.Media.ScaleTransform)All<Border>(mixer).First(b => b.Name == "LevelBar" && b.DataContext is AppVolumeMixerControl.MixerRow r && r.GroupKey == key).RenderTransform).ScaleX;

            Assert.Equal(1, Bar("mochidock-test-loud"));
            Assert.Equal(0, Bar("mochidock-test-quiet"));
            Assert.Equal(40, mixer.Rows[0].VolumePercent); // a level is never taken for a volume

            for (int i = 0; i < 20; i++) mixer.ShowLevels(_ => 0f);
            Assert.Equal(0, Bar("mochidock-test-loud"));
        });
    });

    [Fact]
    public void WheelOverAnAppsSliderChangesItAndElsewhereScrollsTheList() => wpf.Run(() =>
    {
        var mixer = new AppVolumeMixerControl { Width = 340, Height = 120 };
        InWindow(mixer, () =>
        {
            for (int i = 0; i < 6; i++)
                mixer.Rows.Insert(0, new AppVolumeMixerControl.MixerRow($"mochidock-test-app-{i}", "Test", 40, false, false, true, null, new Thickness(7)));
            mixer.UpdateLayout();
            var list = Find<ScrollViewer>(mixer);
            var slider = Find<Slider>(mixer);
            Assert.True(list.ScrollableHeight > 0);
            static void Wheel(UIElement over) => over.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });

            Wheel(slider);
            Assert.Equal(40 - MochiDock.Core.AudioMixer.DefaultVolumeScrollStep, slider.Value);

            var name = All<TextBlock>(mixer).First(t => t.Text == "Test");
            var notch = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
            name.RaiseEvent(notch);
            Assert.False(notch.Handled); // left for the list to scroll

            double before = slider.Value;
            Wheel(slider); // the same scroll, now with a slider under the pointer
            Assert.Equal(before, slider.Value);
        });
    });

    [Fact]
    public void WheelOverAClosedDropDownScrollsThePageAndKeepsTheChoice() => wpf.Run(() =>
    {
        AppResources.Load();
        var combo = new ComboBox { ItemsSource = new[] { "A", "B", "C" }, SelectedIndex = 1, Width = 120 };
        ComboBoxWheelGuard.SetEnabled(combo, true);
        var page = new StackPanel();
        page.Children.Add(combo);
        page.Children.Add(new Border { Height = 2000 });
        var scroll = new ScrollViewer { Content = page };
        InWindow(scroll, () =>
        {
            combo.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
            scroll.UpdateLayout();
            Assert.Equal(1, combo.SelectedIndex);
            Assert.True(scroll.VerticalOffset > 0);
        });
    });

    [Fact]
    public void AnOpenDropDownKeepsTheDockOpen() => wpf.Run(() =>
    {
        var combo = new ComboBox { ItemsSource = new[] { "A", "B" }, Width = 120 };
        var dock = new Grid();
        dock.Children.Add(combo);
        InWindow(dock, () =>
        {
            Assert.False(MainWindow.HasOpenComboBox(dock));
            combo.IsDropDownOpen = true;
            Assert.True(MainWindow.HasOpenComboBox(dock));
            combo.IsDropDownOpen = false;
        });
    });

    // The reason the "⋯" menu and the Control Center menus set their own zoom (0.40.3 had removed it as a "second" zoom).
    [Theory]
    [InlineData(false, 1.0)]
    [InlineData(true, 1.5)]
    public void AMenuOnlyZoomsWithItsOwnTransform(bool own, double expected) => wpf.Run(() =>
    {
        var button = new System.Windows.Controls.Button { Content = "more" };
        var root = new Grid { LayoutTransform = new ScaleTransform(1.5, 1.5) };
        root.Children.Add(button);
        InWindow(root, () =>
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = true };
            menu.Items.Add(new MenuItem { Header = "item" });
            if (own) menu.LayoutTransform = new ScaleTransform(1.5, 1.5);
            try
            {
                menu.IsOpen = true;
                Settle();
                var item = (MenuItem)menu.Items[0]!;
                var window = Window.GetWindow(root)!;
                double zoom = (item.PointToScreen(new Point(100, 0)).X - item.PointToScreen(new Point(0, 0)).X)
                    / (window.PointToScreen(new Point(100, 0)).X - window.PointToScreen(new Point(0, 0)).X);
                Assert.InRange(zoom, expected - 0.03, expected + 0.03);
            }
            finally { menu.IsOpen = false; }
        });
    });

    [Fact]
    public async Task DisplayLevelsAreWrittenInOrderAndBeforeTheMonitorsClose()
    {
        var queue = new DisplayWriteQueue("Test");
        var done = new Collection<string>();
        _ = queue.Enqueue(() => { Thread.Sleep(60); done.Add("older"); });
        _ = queue.Enqueue(() => throw new InvalidOperationException("a monitor that does not answer"));
        _ = queue.Enqueue(() => done.Add("last level"));
        _ = queue.Enqueue(() => done.Add("close"));
        await queue.Idle;
        Assert.Equal(["older", "last level", "close"], done);
    }
}
