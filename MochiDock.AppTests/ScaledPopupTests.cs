using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using ComboBox = System.Windows.Controls.ComboBox;
using ToolTip = System.Windows.Controls.ToolTip;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class ScaledPopupTests(WpfFixture wpf)
{
    [Fact]
    public void ComboBox_InScaledContainer_DoesNotDoubleScaleDropDown() => wpf.Run(() =>
    {
        AppResources.Load();
        var root = new Grid { LayoutTransform = new ScaleTransform(1.25, 1.25) };
        var combo = new ComboBox
        {
            Width = 160,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            ItemsSource = new[] { "A", "B" },
            SelectedIndex = 0,
        };
        root.Children.Add(combo);

        var window = new Window
        {
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Left = -32000,
            Top = -32000,
            Width = 300,
            Height = 120,
            Content = root,
        };
        ThemeService.ApplyTheme(window, ThemePolicy.Default);

        try
        {
            window.Show();
            combo.ApplyTemplate();
            combo.IsDropDownOpen = true;
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);

            var dropDown = Assert.IsType<Grid>(combo.Template.FindName("DropDown", combo));
            Assert.True(dropDown.LayoutTransform.Value.IsIdentity, "DropDown should not apply a second LayoutTransform.");
            Assert.InRange(dropDown.ActualWidth, combo.ActualWidth - 0.5, combo.ActualWidth + 0.5);
        }
        finally
        {
            combo.IsDropDownOpen = false;
            window.Close();
        }
    });

    [Fact]
    public void ToolTip_DoesNotApplyExtraScaleTransform() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);

        var toolTip = new ToolTip { Content = "Sample tooltip" };
        toolTip.ApplyTemplate();

        Assert.True(toolTip.LayoutTransform.Value.IsIdentity, "ToolTip should not apply an extra LayoutTransform.");
        Assert.False(System.Windows.Application.Current.Resources.Contains("IslandInterfaceScaleTransform"));
    });
}
