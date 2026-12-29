using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>Draws the real dock (MainWindow.xaml, without its window) off-screen on a soft desktop, one frame at a time, with made-up data. Nothing of the app starts.</summary>
internal sealed class PromoStage : IDisposable
{
    public const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public const int Fps = 30;
    private static readonly JsonSerializerOptions s_indented = new() { WriteIndented = true };
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    public readonly double Width, Height, Scale;
    public readonly Grid Root = new() { ClipToBounds = true };
    public readonly Canvas Desktop = new();
    public readonly Grid Dock;
    public readonly MainViewModel Model;
    private readonly HwndSource _source;
    private readonly RenderTargetBitmap _bitmap;
    private readonly byte[] _pixels;
    private readonly string _name;
    private readonly Process? _ffmpeg;
    private readonly List<object> _taps = [], _moves = [], _cues = [];
    private readonly List<string> _marks = [];
    private double[]? _pointer;
    private (double X, double Y) _at;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly string _folder = Environment.GetEnvironmentVariable("MOCHIDOCK_FILM") ?? "";
    public int Frame { get; private set; }
    public double Seconds => (double)Frame / Fps;

    public PromoStage(string name, double width, double height, double scale, string theme = ThemePolicy.Default)
    {
        // MOCHIDOCK_FILM_SCALE draws a quick, smaller film.
        if (double.TryParse(Environment.GetEnvironmentVariable("MOCHIDOCK_FILM_SCALE"), System.Globalization.CultureInfo.InvariantCulture, out double quick)) scale = quick;
        (_name, Width, Height, Scale) = (name, width, height, scale);
        AppResources.Load();
        TakeClock();
        SetTheme(theme);
        Model = NewModel();
        Dock = LoadDock();
        Dock.DataContext = Model;
        Root.Width = width; Root.Height = height;
        Root.Background = Wallpaper((int)(width * scale), (int)(height * scale));
        Root.Children.Add(Desktop);
        Root.Children.Add(Dock);
        Root.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(Root, TextRenderingMode.Grayscale);
        // An invisible 1 x 1 window far outside every screen, so that controls load and animate.
        _source = new HwndSource(new HwndSourceParameters("Promo stage") { WindowStyle = unchecked((int)0x80000000), PositionX = -32000, PositionY = -32000, Width = 1, Height = 1 });
        _source.RootVisual = Root;
        VisualTreeHelper.SetRootDpi(Root, new DpiScale(scale, scale));
        // The notch, as MainWindow.ApplyDockStyle sets it.
        Part<StackPanel>("CompactContainer").Margin = new Thickness(9, 0, 9, 0);
        foreach (var chrome in new[] { Pill, Expanded }) { chrome.IsNotch = true; chrome.CornerRadius = new CornerRadius(0, 0, 20, 20); }
        Expanded.Margin = new Thickness(9, 0, 9, 0);
        Expanded.BorderThickness = new Thickness(1.2, 0, 1.2, 1.2);
        int w = (int)(width * scale), h = (int)(height * scale);
        _bitmap = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        _pixels = new byte[w * h * 4];
        if (_folder.Length > 0)
        {
            Directory.CreateDirectory(_folder);
            _ffmpeg = Process.Start(new ProcessStartInfo("ffmpeg", $"-v error -y -f rawvideo -pix_fmt bgra -s {w}x{h} -r {Fps} -i - -c:v libx264 -preset veryfast -crf 8 -pix_fmt yuv420p \"{Path.Combine(_folder, name + ".mp4")}\"") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
        }
    }

    public IslandChrome Pill => Part<IslandChrome>("CompactPillBorder");
    public IslandChrome Expanded => Part<IslandChrome>("ExpandedBorder");
    public T Part<T>(string name) => (T)(Dock.FindName(name) ?? throw new InvalidOperationException("No " + name));

    public static void SetTheme(string theme) => ThemeService.ApplyTheme(new Window(), theme);
    /// <summary>Another theme while the stage is shown: its tree is in no app window, so it is told to look its brushes up again.</summary>
    public void Theme(string theme)
    {
        SetTheme(theme);
        foreach (var part in CardPicture.Descendants(Root).ToList())
        {
            if (part is MascotControl mascot) mascot.ApplyTheme(MascotControl.CurrentTheme, MascotControl.CurrentKind);
            else if (part is MascotStatusBadge badge) badge.ApplyTheme(MascotControl.CurrentTheme, MascotControl.CurrentKind);
        }
        Root.Resources.MergedDictionaries.Clear();
        Root.Resources.MergedDictionaries.Add(new ResourceDictionary());
    }
    public static void Set(object target, string field, object? value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
            if (type.GetField(field, Private | BindingFlags.Public) is { } found) { found.SetValue(target, value); return; }
        throw new InvalidOperationException("No field " + field);
    }
    public static object? Call(object target, string method, params object?[] args)
    {
        var found = target.GetType().GetMethods(Private | BindingFlags.Public).First(m => m.Name == method && m.GetParameters().Length == args.Length);
        return found.Invoke(target, args);
    }
    public void Changed(params string[] names)
    {
        foreach (string n in names) Call(Model, "OnPropertyChanged", n);
    }

    /// <summary>A soft gradient with a little noise, so that it shows no bands.</summary>
    private static ImageBrush Wallpaper(int w, int h)
    {
        (double R, double G, double B)[] stops = [(0x8C, 0x98, 0xCC), (0xB4, 0xA4, 0xD8), (0xE0, 0xB4, 0xCB)];
        var noise = new Random(7);
        var pixels = new byte[w * h * 4];
        for (int y = 0, i = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double p = (0.45 * x / w + 0.55 * y / h) * 2, n = noise.NextDouble();
                var (a, b, t) = p < 1 ? (stops[0], stops[1], p) : (stops[1], stops[2], p - 1);
                pixels[i++] = (byte)(a.B + (b.B - a.B) * t + n); pixels[i++] = (byte)(a.G + (b.G - a.G) * t + n); pixels[i++] = (byte)(a.R + (b.R - a.R) * t + n); pixels[i++] = 255;
            }
        var picture = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4);
        picture.Freeze();
        return new ImageBrush(picture) { Stretch = Stretch.Fill };
    }

    private static Grid LoadDock()
    {
        var doc = XDocument.Load(Path.Combine(AppResources.RepoRoot, "MochiDock", "MainWindow.xaml"));
        var window = doc.Root!;
        XNamespace wpf = window.Name.Namespace;
        var handlers = typeof(MainWindow).GetMethods(Private | BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(m => m.Name).ToHashSet();
        foreach (var element in window.DescendantsAndSelf().ToList())
        {
            element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None && handlers.Contains(a.Value)).Remove();
            // Event setters of styles need the window's code too.
            if (element.Name.LocalName == "EventSetter") element.Remove();
        }
        // The cards themselves are drawn apart (see ShowCard): their Loaded code reads hardware, radios and accounts.
        var cards = window.Descendants().Single(e => (string?)e.Attribute(X + "Name") == "CardTransitions");
        cards.ReplaceWith(new XElement(wpf + "Border", new XAttribute(X + "Name", "CardSlot"), new XAttribute("Grid.Row", "2")));
        // The real clock never shows: the scenes say what time it is.
        foreach (var (path, part) in new[] { ("{Binding CurrentDateText}", "HeaderDateText"), ("{Binding CurrentTimeText}", "PromoHeaderTime") })
            foreach (var text in window.Descendants().Where(e => (string?)e.Attribute("Text") == path).ToList())
            {
                text.SetAttributeValue("Text", "");
                if (text.Attribute("Style")?.Value.Contains("Header") == true) text.SetAttributeValue(X + "Name", part);
            }
        var root = new XElement(wpf + "Grid", window.Attributes().Where(a => a.IsNamespaceDeclaration));
        foreach (var child in window.Elements())
        {
            if (child.Name.LocalName == "Window.Resources") root.Add(new XElement(wpf + "Grid.Resources", child.Nodes()));
            else if (!child.Name.LocalName.StartsWith("Window.")) root.Add(child);
        }
        string xaml = System.Text.RegularExpressions.Regex.Replace(root.ToString(SaveOptions.DisableFormatting), "clr-namespace:(MochiDock[.A-Za-z]*)(?=\")", m => m.Value + ";assembly=" + (m.Groups[1].Value.StartsWith("MochiDock.Core") ? "MochiDock.Core" : "MochiDock"));
        return (Grid)XamlReader.Parse(xaml);
    }

    private static MainViewModel NewModel()
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        var settings = new AppSettings
        {
            EnablePrayerTimes = false, EnableDesktopCompanion = false, QuietHoursEnabled = false, ShowWeatherInCapsule = false, ShowPrayerInCapsule = false, ShowAgentStatusInCapsule = true,
            AgentIndicatorStyle = "Bubble", ShowTodayTab = true, EnableWorldClock = true, ShowQuickControlsTab = true, ShowFileShelfTab = true, DockStyle = "Notch", DockVisibilityMode = "Always", OnboardingDismissed = true,
        };
        Set(model, "_settings", settings);
        Set(model, "_displayAwake", true);
        Set(model, "_currentMedia", new MediaInfo());
        Set(model, "_hardwareStats", new HardwareStats());
        Set(model, "_notificationQueue", new List<IslandCardType>());
        Set(model, "_hardwareNoticeTimer", new DispatcherTimer());
        Set(model, "_agentNews", new List<AiAgentTransition>());
        Set(model, "<Battery>k__BackingField", new BatteryViewModel(model));
        Set(model, "<Updates>k__BackingField", new UpdatesViewModel(model));
        return model;
    }
    public void Dispose()
    {
        if (_ffmpeg != null) { _ffmpeg.StandardInput.Close(); _ffmpeg.WaitForExit(); }
        _source.Dispose();
        if (_folder.Length > 0)
            File.WriteAllText(Path.Combine(_folder, _name + ".json"), JsonSerializer.Serialize(new { length = Seconds, width = Width, height = Height, scale = Scale, pointer = _pointer, moves = _moves, taps = _taps, cues = _cues, perFrame = Math.Round(_clock.Elapsed.TotalMilliseconds / Math.Max(1, Frame), 1) }, s_indented));
    }

    // ---- Time ----

    /// <summary>Sets WPF's animation clock (its own clock for tests), so animations keep their speed however long a picture takes.</summary>
    private void Tick(double seconds)
    {
        s_testClock.GetType().GetProperty("CurrentTime", Private | BindingFlags.Public)!.SetValue(s_testClock, TimeSpan.FromSeconds(_began + seconds));
        s_timeManager.GetType().GetMethod("Tick", Private | BindingFlags.Public)!.Invoke(s_timeManager, null);
    }
    private static object s_testClock = null!, s_timeManager = null!;
    private double _began;
    private void TakeClock()
    {
        var core = typeof(Visual).Assembly;
        var context = core.GetType("System.Windows.Media.MediaContext")!.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Dispatcher.CurrentDispatcher])!;
        s_timeManager = context.GetType().GetProperty("TimeManager", Private)!.GetValue(context)!;
        var clock = s_timeManager.GetType().GetProperty("Clock", Private | BindingFlags.Public)!;
        s_testClock = Activator.CreateInstance(s_timeManager.GetType().GetNestedType("TestTimingClock", BindingFlags.NonPublic | BindingFlags.Public)!, nonPublic: true)!;
        _began = 1000 + ((TimeSpan)clock.GetValue(s_timeManager)!.GetType().GetInterfaces().First(i => i.Name == "IClock").GetProperty("CurrentTime")!.GetValue(clock.GetValue(s_timeManager))!).TotalSeconds;
        clock.SetValue(s_timeManager, s_testClock);
        Tick(0);
    }

    /// <summary>Draws one picture.</summary>
    public void Shoot()
    {
        Tick(Seconds);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        Tick(Seconds);   // animations that began a moment ago
        Root.Measure(new Size(Width, Height));
        Root.Arrange(new Rect(0, 0, Width, Height));
        Root.UpdateLayout();
        _bitmap.Clear();
        _bitmap.Render(Root);
        if (_ffmpeg != null)
        {
            _bitmap.CopyPixels(_pixels, _bitmap.PixelWidth * 4, 0);
            _ffmpeg.StandardInput.BaseStream.Write(_pixels);
        }
        if (Frame % 15 == 0) KeepAwake();
        Frame++;
    }
    /// <summary>Drawing takes several times longer than the film lasts, and the mascots' timers run on real time: no naps, and fewer blinks.</summary>
    private void KeepAwake()
    {
        foreach (var mascot in CardPicture.Descendants(Root).OfType<MascotControl>())
        {
            foreach (string timer in new[] { "_idleSleepTimer", "_habitTimer", "_idleGazeTimer", "_cursorWatchTimer" }) Timer(mascot, timer).Stop();
            var blink = Timer(mascot, "_blinkTimer");
            if (blink.Interval < TimeSpan.FromSeconds(18)) blink.Interval = TimeSpan.FromSeconds(18);
        }
        static DispatcherTimer Timer(MascotControl mascot, string name) => (DispatcherTimer)typeof(MascotControl).GetField(name, Private)!.GetValue(mascot)!;
    }
    public void Wait(double seconds) => Play(seconds * Calm, _ => { });
    /// <summary>How much longer the pauses last: the wide tour is slower than the short.</summary>
    public static double Calm = 1;
    /// <summary>Runs <paramref name="draw"/> with 0 to 1 over the seconds.</summary>
    public void Play(double seconds, Action<double> draw)
    {
        int frames = Math.Max(1, (int)Math.Round(seconds * Fps));
        for (int i = 1; i <= frames; i++) { draw((double)i / frames); Shoot(); }
    }
    public static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);
    public static double EaseInOut(double t) => t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;

    // ---- Pointer: drawn later, from these numbers ----

    public void Point(double x, double y) { _pointer = [x, y]; _at = (x, y); }
    /// <summary>Moves while the picture goes on; <paramref name="draw"/> gets the place on every frame.</summary>
    public void Move(double x, double y, double seconds, Action<double, double>? draw = null)
    {
        var from = _at;
        _moves.Add(new { t = Seconds, length = seconds, x, y });
        Play(seconds, p => draw?.Invoke(from.X + (x - from.X) * EaseInOut(p), from.Y + (y - from.Y) * EaseInOut(p)));
        _at = (x, y);
    }
    public void Tap() => _taps.Add(new { t = Seconds, x = _at.X, y = _at.Y });
    public void Cue(string name) => _cues.Add(new { t = Seconds, name });
    public Point Middle(FrameworkElement element) { Root.UpdateLayout(); return element.TranslatePoint(new Point(element.ActualWidth / 2, element.ActualHeight / 2), Root); }

    // ---- The dock ----

    public void Header(string date, string time) { Part<TextBlock>("HeaderDateText").Text = date; Part<TextBlock>("PromoHeaderTime").Text = time; }

    /// <summary>Puts a picture of a card in the open dock. The card itself is never loaded. Call it again after the card changed.</summary>
    public void ShowCard(FrameworkElement card, double dockWidth, double dockHeight)
    {
        double w = dockWidth - 28 - 2.4, h = dockHeight - 64;
        for (int pass = 0; pass < 2; pass++)
        {
            card.InvalidateMeasure();
            card.Measure(new Size(w, h));
            card.Arrange(new Rect(0, 0, w, h));
            card.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            card.UpdateLayout();
            // These lines wait for Loaded before they show their text.
            foreach (var line in CardPicture.Descendants(card).OfType<MarqueeTextBlock>())
            {
                ((TextBlock)line.FindName("PrimaryText")).Text = line.Text;
                if (line.FindName("ContentPanel") is UIElement panel) panel.Opacity = 1;
            }
        }
        var picture = new RenderTargetBitmap((int)Math.Round(w * Scale), (int)Math.Round(h * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        picture.Render(card);
        _card = card;
        Part<Border>("CardSlot").Child = new Image { Source = picture, Width = w, Height = h, Stretch = Stretch.Fill, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
    }
    /// <summary>A picture of a full-screen view over everything, laid out at its own size.</summary>
    public Image Cover(FrameworkElement view, double width, double height)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            view.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            view.UpdateLayout();
        }
        double dpi = 96 * Width * Scale / width;
        var picture = new RenderTargetBitmap((int)(Width * Scale), (int)(Height * Scale), dpi, dpi, PixelFormats.Pbgra32);
        picture.Render(view);
        var image = new Image { Source = picture, Width = Width, Height = Height, Stretch = Stretch.Fill };
        Root.Children.Add(image);
        return image;
    }
    private FrameworkElement? _card;
    /// <summary>Where a part of the shown card is on the stage.</summary>
    public Point InCard(FrameworkElement part, double x, double y) => part.TranslatePoint(new Point(x, y), _card!) + (Vector)Part<Border>("CardSlot").TranslatePoint(default, Root);
    public Point InCard(FrameworkElement part) => InCard(part, part.ActualWidth / 2, part.ActualHeight / 2);
    /// <summary>MainWindow.ApplyExpandState: from 290 x 40 in 220 ms.</summary>
    public void Open(double width, double height)
    {
        Part<StackPanel>("CompactContainer").Visibility = Visibility.Collapsed;
        Expanded.Visibility = Visibility.Visible;
        Play(MotionTokens.ExpandMs / 1000.0, p => { Expanded.Width = 290 + (width - 290) * EaseOut(p); Expanded.Height = 40 + (height - 40) * EaseOut(p); });
    }
}
