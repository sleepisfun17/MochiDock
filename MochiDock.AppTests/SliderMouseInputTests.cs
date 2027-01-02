using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using MochiDock.Services;
using MochiDock.Views;
using Xunit;
using Point = System.Windows.Point;

namespace MochiDock.AppTests;

/// <summary>
/// Feeds raw mouse reports to WPF, as its window hook does for each mouse message, over a nearly invisible window (WPF only
/// hit-tests windows on the desktop), so the whole WPF input path runs (preview events, the slider's own
/// press handling, capture). Calling the drag code directly passed while a real press did nothing. The real pointer never moves.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class SliderMouseInputTests(WpfFixture wpf)
{
    private const string Move = "Activate, AbsoluteMove", LeftDown = Move + ", Button1Press", LeftUp = Move + ", Button1Release";
    private const int VkLeftButton = 1;

    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] keys);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] keys);

    /// <summary>WPF has no public way in for raw mouse input, so this builds its internal report by reflection.</summary>
    private static void Report(PresentationSource source, string actions, int x, int y)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var core = typeof(InputManager).Assembly;
        Type Internal(string name) => core.GetType("System.Windows.Input." + name, throwOnError: true)!;
        var report = Internal("RawMouseInputReport").GetConstructors(any).Single().Invoke(
            [InputMode.Foreground, Environment.TickCount, source, Enum.Parse(Internal("RawMouseActions"), actions), x, y, 0, IntPtr.Zero]);
        var args = (InputEventArgs)Internal("InputReportEventArgs").GetConstructors(any).Single().Invoke([Mouse.PrimaryDevice, report]);
        args.RoutedEvent = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", any)!.GetValue(null)!;
        InputManager.Current.ProcessInput(args);
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    /// <summary>A drag only goes on while the button reads as held. This sets that for the test's thread alone.</summary>
    private static void HoldLeftButton(bool held)
    {
        var keys = new byte[256];
        GetKeyboardState(keys);
        keys[VkLeftButton] = held ? (byte)0x80 : (byte)0;
        SetKeyboardState(keys);
    }

    [Theory]
    [InlineData(0.25, 0.75)]
    [InlineData(0.80, 0.30)]
    public void PressingTheTrackAndMovingDragsTheSlider(double from, double to) => wpf.Run(() =>
    {
        AppResources.Load();
        var slider = new Slider { Style = (Style)Application.Current.FindResource("ModernDarkSlider"), Maximum = 100, Value = 50, Width = 300 };
        var window = new Window
        {
            ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Opacity = 0.02, Topmost = true,
            Left = SystemParameters.WorkArea.Left, Top = SystemParameters.WorkArea.Top, Width = 320, Height = 30, Content = slider,
        };
        try
        {
            window.Show();
            Drag(window, slider, from, to);
        }
        finally { HoldLeftButton(false); window.Close(); }
    });

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(System.Drawing.Point point);

    [Fact]
    public void TheSliderAboveTheTrayIconCanBeDragged() => wpf.Run(() =>
    {
        AppResources.Load();
        var window = new TrayVolumeWindow();
        var chosen = new List<int>();
        int muteClicks = 0;
        window.LevelChosen += chosen.Add;
        window.MuteClicked += () => muteClicks++;
        try
        {
            var area = MultiMonitorHelper.GetTargetScreen()!.WorkingArea;
            window.ShowAbove(area.Left + 400, area.Bottom, area.Left + 424, area.Bottom + 24, 50, false, 1.0, hideFromCapture: false);
            Assert.Empty(chosen);   // showing a level is not choosing one
            var slider = (Slider)window.FindName("LevelSlider");
            Drag(window, slider, 0.25, 0.75);
            Assert.InRange(chosen[0], 21, 29);
            Assert.InRange(chosen[^1], 71, 79);

            // Windows itself has to give the window the mouse, not only WPF.
            var middle = slider.PointToScreen(new Point(slider.ActualWidth / 2, slider.ActualHeight / 2));
            Assert.Equal(new WindowInteropHelper(window).Handle, WindowFromPoint(new System.Drawing.Point((int)middle.X, (int)middle.Y)));

            int count = chosen.Count;
            window.Follow(10, muted: false);   // a change made elsewhere moves it without choosing a level
            Assert.Equal(count, chosen.Count);
            ((Button)window.FindName("MuteButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(1, muteClicks);
        }
        finally { HoldLeftButton(false); window.CloseForExit(); }
    });

    /// <summary>Presses the track at one share of its width and drags to another.</summary>
    private static void Drag(Window window, Slider slider, double from, double to)
    {
        window.UpdateLayout();
        var source = (HwndSource)PresentationSource.FromVisual(window);
        var track = (Track)slider.Template.FindName("PART_Track", slider);

        Point Pixels(double share)
        {
            var root = track.TranslatePoint(new Point(track.ActualWidth * share, track.ActualHeight / 2), window);
            return source.CompositionTarget.TransformToDevice.Transform(root);
        }

        void Send(string actions, double share, bool down)
        {
            var px = Pixels(share);
            HoldLeftButton(down);
            Report(source, actions, (int)px.X, (int)px.Y);
        }

        // Taking the capture makes WPF read the real pointer, so the press has to be where the pointer already is: bring the
        // window to it, and try again if someone moves the mouse meanwhile.
        System.Drawing.Point before = default, after = default;
        for (int attempt = 0; attempt < 100; attempt++)
        {
            GetCursorPos(out before);
            var press = Pixels(from);
            SetWindowPos(source.Handle, IntPtr.Zero, before.X - (int)press.X, before.Y - (int)press.Y, 0, 0, 0x0001 | 0x0004 | 0x0010); // no size, z-order or activation
            window.UpdateLayout();
            Send(Move, from, false);
            if (slider.IsMouseOver)
            {
                Send(LeftDown, from, true);
                GetCursorPos(out after);
                if (before == after) break;
                Send(LeftUp, from, false);
                slider.Value = 50;
            }
            // The window can only be hit once its first frame is on the desktop.
            Thread.Sleep(20);
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        }
        Assert.True(slider.IsMouseOver, "The test's mouse input did not reach the slider.");
        Assert.True(before == after, "The mouse kept moving, so the press could not be tested.");
        Assert.InRange(slider.Value, from * 100 - 4, from * 100 + 4);
        Assert.True(track.Thumb.IsDragging, "The press did not start a drag.");

        Send(Move, (from + to) / 2, true);
        window.UpdateLayout(); // in the app, layout runs before the next mouse move is read
        Send(Move, to, true);
        Assert.InRange(slider.Value, to * 100 - 4, to * 100 + 4);

        Send(LeftUp, to, false);
        Assert.False(track.Thumb.IsDragging);
        Assert.Null(Mouse.Captured);
    }
}
