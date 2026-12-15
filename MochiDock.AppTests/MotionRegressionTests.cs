using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MochiDock.Controls;
using Xunit;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class MotionRegressionTests(WpfFixture wpf)
{
    [Fact]
    public void CardSelectionMotion_ClonesFrozenScaleTransformWithoutThrowing()
    {
        wpf.Run(() =>
        {
            var frozen = new ScaleTransform(1, 0.25);
            frozen.Freeze();

            var bar = new Border { RenderTransform = frozen, Opacity = 0 };

            CardSelectionMotion.SetIsSelected(bar, true);

            Assert.NotSame(frozen, bar.RenderTransform);
            Assert.Equal(1.0, bar.Opacity);
            Assert.Equal(1.0, ((ScaleTransform)bar.RenderTransform).ScaleY);
        });
    }

    [Fact]
    public void StaggerMotion_UnsubscribesWhenDisabledBeforeLoad()
    {
        wpf.Run(() =>
        {
            var panel = new StackPanel();
            StaggerMotion.SetEnabled(panel, true);
            StaggerMotion.SetEnabled(panel, false);

            panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

            Assert.Empty(panel.Children);
        });
    }

    [Fact]
    public async Task RefreshFeedback_ClearsBusyEvenWhenWorkThrows()
    {
        var tcs = new TaskCompletionSource();
        wpf.Run(() =>
        {
            var button = new Button { Content = "Refresh" };
            _ = RunAndVerifyAsync(button, tcs);
        });
        await tcs.Task;

        static async Task RunAndVerifyAsync(Button button, TaskCompletionSource tcs)
        {
            try
            {
                await RefreshFeedback.RunAsync(button, () => throw new InvalidOperationException("boom"));
                Assert.False(RefreshFeedback.GetIsBusy(button));
                Assert.True(button.IsEnabled);
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        }
    }
}
