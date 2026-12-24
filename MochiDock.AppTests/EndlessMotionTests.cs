using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Xml.Linq;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>Endless animations run capped, and stop while hidden, with the PC locked and with the display off. Real controls, off screen.</summary>
[Collection(WpfCollection.Name)]
public sealed class EndlessMotionTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private)!.GetValue(owner)!;

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Whether it moves within half a second: at 30 frames a second a busy PC can be late with the first one.</summary>
    private static bool Moves(Func<bool> moved)
    {
        for (int i = 0; i < 10; i++) { Wait(50); if (moved()) return true; }
        return false;
    }

    private void Shown(Func<FrameworkElement> create, Action<Window> check) => wpf.Run(() =>
    {
        AppResources.Load();
        var window = new Window { Left = -20000, Top = -20000, Width = 400, Height = 120, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = create() };
        try { window.Show(); Pump(); check(window); }
        finally { MotionPause.SetLocked(false); MotionPause.SetDisplayAwake(true); window.Close(); }
    });

    // Running, then stopped by each reason and running again after it.
    private static void AssertStopsWhenUnseen(FrameworkElement element, Func<bool> running)
    {
        void Expect(bool expected, string when) { Pump(); Assert.True(expected == running(), when); }
        Expect(true, "shown");
        MotionPause.SetLocked(true); Expect(false, "locked");
        MotionPause.SetDisplayAwake(false); MotionPause.SetLocked(false); Expect(false, "display off");
        MotionPause.SetDisplayAwake(true); Expect(true, "display on again");
        element.Visibility = Visibility.Collapsed; Expect(false, "hidden");
        element.Visibility = Visibility.Visible; Expect(true, "shown again");
    }

    [Fact]
    public void EndlessSetsTheCapOnTheAnimationItself()
    {
        wpf.Run(() =>
        {
            var animation = MotionTokens.Endless(new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1)));
            Assert.Equal(RepeatBehavior.Forever, animation.RepeatBehavior);
            Assert.Equal(30, Timeline.GetDesiredFrameRate(animation));
        });
    }

    [Fact]
    public void EqualizerBarStopsWhenUnseen()
    {
        var xaml = XDocument.Load(Path.Combine(AppResources.RepoRoot, "MochiDock", "MainWindow.xaml"));
        var bar = xaml.Descendants().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == "EqAnim1"))
            .Ancestors().Skip(1).First(e => e.Name.LocalName == "Border");
        foreach (var ns in xaml.Root!.Attributes().Where(a => a.IsNamespaceDeclaration && a.Name.LocalName is "x" or "controls")) bar.SetAttributeValue(ns.Name, ns.Value);
        string markup = bar.ToString().Replace("clr-namespace:MochiDock.Controls\"", "clr-namespace:MochiDock.Controls;assembly=MochiDock\"");
        if (!SystemParameters.ClientAreaAnimation) return;   // the trigger asks Windows itself
        Shown(() => { var b = (Border)XamlReader.Parse(markup); b.DataContext = new { IsAudioWaveformVisible = true }; return b; }, window =>
        {
            var border = (Border)window.Content;
            var storyboard = ((BeginStoryboard)border.Style.Triggers.Single().EnterActions.Single()).Storyboard;
            Assert.Equal(30, Timeline.GetDesiredFrameRate(storyboard));
            AssertStopsWhenUnseen(border, () => Moves(() => ((ScaleTransform)border.RenderTransform).ScaleY != 0.57));   // 0.57 is the resting height
        });
    }

    [Fact]
    public void IndeterminateProgressBarIsCapped() => wpf.Run(() =>
    {
        AppResources.Load();
        var style = (Style)Application.Current.Resources[typeof(ProgressBar)];
        var template = (ControlTemplate)style.Setters.OfType<Setter>().Single(x => x.Property == Control.TemplateProperty).Value;
        var begin = (BeginStoryboard)template.Triggers.OfType<MultiDataTrigger>().Single().EnterActions.Single();
        Assert.Equal(30, Timeline.GetDesiredFrameRate(begin.Storyboard));
    });

    [Fact]
    public void IndeterminateProgressBarMovesAndStopsWhenUnseen()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        Shown(() => new ProgressBar { IsIndeterminate = true }, window =>
        {
            var bar = (ProgressBar)window.Content;
            var moving = (Border)bar.Template.FindName("IndeterminateBar", bar);
            bool Runs() => Moves(() => moving.RenderTransform.Value.OffsetX != -80);   // -80 is the resting place, out of view
            AssertStopsWhenUnseen(bar, Runs);
            bar.IsIndeterminate = false;
            Assert.False(Runs());
        });
    }

    [Fact]
    public void ChargingGaugeAndRefreshGlyphStopWhenUnseen()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        Shown(() => new BatteryGauge { Percent = 60, Charging = true }, window =>
        {
            var gauge = (BatteryGauge)window.Content;
            AssertStopsWhenUnseen(gauge, () => Field<Border>(gauge, "fill").HasAnimatedProperties);
        });
        Shown(() => new Button { Content = "↻ Refresh" }, window =>
        {
            var button = (Button)window.Content;
            RefreshFeedback.SetIsBusy(button, true);
            var glyph = ((StackPanel)button.Content).Children[0];
            var spin = (RotateTransform)glyph.RenderTransform;
            AssertStopsWhenUnseen(button, () => spin.HasAnimatedProperties);
            RefreshFeedback.SetIsBusy(button, false);
            Assert.False(spin.HasAnimatedProperties);
            MotionPause.SetLocked(true); MotionPause.SetLocked(false);
            Assert.False(spin.HasAnimatedProperties);   // it no longer listens
        });
    }

    [Fact]
    public void SleepingMascotStopsWhenUnseen()
    {
        var animations = typeof(MascotControl).GetField("_animationsOverride", Private)!;
        try
        {
            animations.SetValue(null, true);
            Shown(() => new MascotControl { Width = 32, Height = 28, DisableSpin = true, Mood = MascotMood.Sleeping }, window =>
            {
                var mascot = (MascotControl)window.Content;
                var body = (TranslateTransform)mascot.FindName("BodyBounceTransform");
                AssertStopsWhenUnseen(mascot, () => body.HasAnimatedProperties);
                MotionPause.SetLocked(true);
                Assert.False(Field<bool>(mascot, "_isRenderingHooked"));
                Assert.False(Field<DispatcherTimer>(mascot, "_cursorWatchTimer").IsEnabled);
            });
        }
        finally { animations.SetValue(null, null); }
    }

    [Fact]
    public void TextThatFitsIsTimedWithoutDrawingFrames()
    {
        int cycles = 0;
        Shown(() =>
        {
            var text = new MarqueeTextBlock { Text = "Short", RaiseCycleCompleted = true };
            text.CycleCompleted += (_, _) => cycles++;
            return text;
        }, window =>
        {
            var text = (MarqueeTextBlock)window.Content;
            var timer = Field<DispatcherTimer>(text, "_fitTimer");
            Assert.False(Field<bool>(text, "_isRenderingHooked"));
            Assert.Equal(TimeSpan.FromSeconds(3.5), timer.Interval);
            AssertStopsWhenUnseen(text, () => timer.IsEnabled);
            text.Text = "Other";
            Assert.False(timer.IsEnabled);   // stopped at once, not when the new text is laid out
            Pump();
            Assert.True(timer.IsEnabled);
            timer.Interval = TimeSpan.FromMilliseconds(30);
            Wait(200);
            Assert.Equal(1, cycles);
            Assert.False(timer.IsEnabled);
            window.Content = null;
            Pump();
            Assert.False(timer.IsEnabled);
        });
    }

    [Fact]
    public void LongTextStillScrollsAtItsOwnSpeed()
    {
        Shown(() => new MarqueeTextBlock { Text = new string('W', 120), ScrollSpeed = 400 }, window =>
        {
            var text = (MarqueeTextBlock)window.Content;
            AssertStopsWhenUnseen(text, () => Field<bool>(text, "_isRenderingHooked"));
            var clock = Field<System.Diagnostics.Stopwatch>(text, "_stopwatch");
            var move = (TranslateTransform)text.FindName("TranslateTransform");
            Wait(2600);
            double expected = (clock.Elapsed.TotalSeconds - 2) * 400;   // after the 2 s pause at the start
            Assert.InRange(-move.X, expected - 60, expected + 1);
        });
    }
}
