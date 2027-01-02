using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.Views;

/// <summary>Everything the privacy screen may show; what its settings leave out is empty here.</summary>
public sealed record PrivacyScreenSnapshot(
    WeatherInfo? WeatherInfo,
    string WeatherText,
    string PrayerText,
    string MeetingText,
    string MediaText,
    PrivacyScreenNotificationProjection Notifications,
    PrivacyScreenNotificationDetail Detail)
{
    public string SongTitle { get; init; } = "";
    public string SongArtist { get; init; } = "";
    public BitmapSource? AlbumArt { get; init; }
    public string WeatherDetails { get; init; } = "";
    public IReadOnlyList<HourlyForecast> Hours { get; init; } = [];
    public IReadOnlyList<PrivacyMeetingRow> Meetings { get; init; } = [];
    public int MoreMeetings { get; init; }
    public IReadOnlyList<PrivacyPrayerRow> Prayers { get; init; } = [];
    /// <summary>"Prayer", or the Ramadan countdown while there is one.</summary>
    public string PrayerHeading { get; init; } = "Prayer";
    /// <summary>The song's place (0 to 1, null without a length) and its lyric line. Read more often than the rest.</summary>
    public Func<(double? Progress, string Lyric)>? Song { get; init; }
}

/// <summary>
/// The dim overlay of the privacy screen on the primary display. It grows with the display (<see cref="PrivacyScreenLayout"/>); on wide
/// ones music is left of the clock and today's meetings and prayers are right of it. Against burn-in every area moves now and then, at
/// its own time and in its own direction, and fades while it does.
/// </summary>
public partial class PrivacyScreenView : UserControl
{
    private const double AreaOpacity = 0.62;
    private const int DriftSeconds = 45;

    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _songTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly FrameworkElement[] _areas;
    private readonly PrivacyScreenScaleMetrics _metrics = PrivacyScreenPolicy.Metrics;
    private PrivacyScreenSize _size = PrivacyScreenSize.Medium;
    private PrivacyScreenLayout _layout = PrivacyScreenLayout.For(1280, 720);
    private Func<PrivacyScreenSnapshot>? _snapshotProvider;
    private PrivacyScreenSnapshot? _shown;
    private string? _lastSnapshotFingerprint;
    private int _tickCount;

    public PrivacyScreenView()
    {
        InitializeComponent();
        _areas = [CenterArea, MusicArea, DayArea, BottomArea];
        foreach (var area in _areas)
        {
            area.Opacity = AreaOpacity;
            area.RenderTransform = new TranslateTransform();
        }
        SizeChanged += (_, e) => ApplyLayout(e.NewSize);
        _clockTimer.Tick += (_, _) => Tick();
        _songTimer.Tick += (_, _) => RefreshSong();
    }

    public void Start(string theme, string mascotChoice, PrivacyScreenSize size, string hint, Func<PrivacyScreenSnapshot>? snapshotProvider)
    {
        _size = size;
        _snapshotProvider = snapshotProvider;
        SleepingMascot.ApplyTheme(MascotControl.ToMascotTheme(theme), MascotChoice.Resolve(mascotChoice, theme));
        HintText.Text = hint;
        ApplyMetrics();
        _clockTimer.Start();
        UpdateClock();
        RefreshSnapshot();
    }

    public void Stop()
    {
        _clockTimer.Stop();
        _songTimer.Stop();
    }

    private void Tick()
    {
        UpdateClock();
        RefreshSnapshot();
        _tickCount++;
        // One column moves as a whole; side by side, the areas take turns.
        for (int i = 0; i < _areas.Length; i++)
        {
            int late = _layout.IsWide ? i * (DriftSeconds / _areas.Length) : 0;
            if (_tickCount > late && (_tickCount - late) % DriftSeconds == 0) Drift(_areas[i], i, (_tickCount - late) / DriftSeconds);
        }
    }

    private void Drift(FrameworkElement area, int index, int step)
    {
        var move = (TranslateTransform)area.RenderTransform;
        var (x, y) = _layout.IsWide
            ? PrivacyScreenPolicy.NextDriftOffset(step + index * 3, 28, area == BottomArea ? 10 : 28)
            : PrivacyScreenPolicy.NextDriftOffset(step, 40, 32);
        if (!MotionTokens.AnimationsEnabled || !area.IsVisible)
        {
            (move.X, move.Y) = (x, y);
            return;
        }
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(0.8));
        fade.Completed += (_, _) =>
        {
            (move.X, move.Y) = (x, y);
            area.BeginAnimation(OpacityProperty, new DoubleAnimation(0, AreaOpacity, TimeSpan.FromSeconds(0.8)) { FillBehavior = FillBehavior.Stop });
        };
        area.BeginAnimation(OpacityProperty, fade);
    }

    private void ApplyLayout(Size size)
    {
        var layout = PrivacyScreenLayout.For(size.Width, size.Height, _size);
        if (layout == _layout) return;
        _layout = layout;
        ApplyMetrics();
        _lastSnapshotFingerprint = null;
        RefreshSnapshot();
    }

    private void ApplyMetrics()
    {
        bool wide = _layout.IsWide;
        StageScale.ScaleX = StageScale.ScaleY = _layout.Scale;
        Stage.Width = _layout.StageWidth;
        StageBox.MaxHeight = _layout.StageHeight * _layout.Scale;
        // One column sits together in the middle; on a wide display the notifications are at the bottom.
        Stage.MinHeight = wide ? _layout.StageHeight : 0;

        SleepingMascot.Width = _metrics.MascotWidth;
        SleepingMascot.Height = _metrics.MascotHeight;
        ClockText.FontSize = _metrics.ClockFontSize * (wide ? 1.8 : 1.4);
        DateText.FontSize = _metrics.DateFontSize * (wide ? 1.2 : 1);
        foreach (var text in new[] { WeatherSummaryText, PrayerSummaryText, MeetingSummaryText, SummarySep1, SummarySep2, MediaTextBlock })
            text.FontSize = _metrics.InfoFontSize;
        SummaryRow.MaxWidth = _metrics.CardWidth + 60;
        WeatherDetailsText.FontSize = _metrics.CardMetaFontSize;
        WeatherDetailsText.MaxWidth = _metrics.CardWidth + 60;
        double icon = _metrics.InfoFontSize + 1;
        WeatherIconHost.Width = WeatherIconHost.Height = icon + 3;
        foreach (var host in new[] { PrayerIconHost, MeetingIconHost, MediaIconHost })
            host.Width = host.Height = icon;
        MediaTextBlock.MaxWidth = _metrics.CardWidth - 28;
        OverflowCountText.FontSize = _metrics.CardMetaFontSize;
        HintText.FontSize = _metrics.CardMetaFontSize;
        NotificationCardsList.MaxWidth = wide ? 3 * (CardWidth + 10) : CardWidth + 10;
    }

    /// <summary>Three cards fit beside each other on a wide display.</summary>
    private double CardWidth => _layout.IsWide ? Math.Min(_metrics.CardWidth, Math.Floor(_layout.StageWidth / 3) - 10) : _metrics.CardWidth;

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText.Text = now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        DateText.Text = DateDisplay.Full(now);
    }

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    private void RefreshSnapshot()
    {
        if (_snapshotProvider == null) return;
        var snap = _snapshotProvider();
        string fp = BuildFingerprint(snap);
        if (ReferenceEquals(snap.AlbumArt, _shown?.AlbumArt) && string.Equals(fp, _lastSnapshotFingerprint, StringComparison.Ordinal)) return;
        _shown = snap;
        _lastSnapshotFingerprint = fp;

        bool wide = _layout.IsWide;
        ShowSummary(snap, wide);
        ShowMusic(snap, wide);
        ShowDay(snap, wide);
        ShowNotifications(snap);
    }

    private void ShowSummary(PrivacyScreenSnapshot snap, bool wide)
    {
        bool hasWeather = !string.IsNullOrWhiteSpace(snap.WeatherText);
        // On a wide display these two have their own area.
        bool hasPrayer = !string.IsNullOrWhiteSpace(snap.PrayerText) && !(wide && snap.Prayers.Count > 0);
        bool hasMeeting = !string.IsNullOrWhiteSpace(snap.MeetingText) && !(wide && snap.Meetings.Count > 0);

        WeatherIconHost.Content = snap.WeatherInfo;
        WeatherIconHost.Visibility = Shown(snap.WeatherInfo != null);
        WeatherSummaryText.Text = snap.WeatherText;
        WeatherSummaryItem.Visibility = Shown(hasWeather);
        PrayerSummaryText.Text = snap.PrayerText;
        PrayerSummaryItem.Visibility = Shown(hasPrayer);
        MeetingSummaryText.Text = snap.MeetingText;
        MeetingSummaryItem.Visibility = Shown(hasMeeting);
        SummarySep1.Visibility = Shown(hasWeather && (hasPrayer || hasMeeting));
        SummarySep2.Visibility = Shown(hasPrayer && hasMeeting);
        SummaryRow.Visibility = Shown(hasWeather || hasPrayer || hasMeeting);

        WeatherDetailsText.Text = snap.WeatherDetails;
        WeatherDetailsText.Visibility = Shown(hasWeather && !string.IsNullOrWhiteSpace(snap.WeatherDetails));

        HoursList.ItemsSource = snap.Hours;
        HoursList.Visibility = Shown(wide && hasWeather && snap.Hours.Count > 0);
    }

    private void ShowMusic(PrivacyScreenSnapshot snap, bool wide)
    {
        bool playing = !string.IsNullOrWhiteSpace(snap.MediaText);
        MediaTextBlock.Text = snap.MediaText;
        MediaPill.Visibility = Shown(playing && !wide);
        MusicArea.Visibility = Shown(playing && wide);
        AlbumArtBrush.ImageSource = snap.AlbumArt;
        AlbumArtFrame.Visibility = Shown(snap.AlbumArt != null);
        SongTitleText.Text = snap.SongTitle;
        SongArtistText.Text = snap.SongArtist;
        SongArtistText.Visibility = Shown(!string.IsNullOrWhiteSpace(snap.SongArtist));
        LyricText.Visibility = Visibility.Collapsed;
        if (playing && wide && snap.Song != null)
        {
            RefreshSong();
            if (_clockTimer.IsEnabled) _songTimer.Start();
        }
        else _songTimer.Stop();
    }

    private void RefreshSong()
    {
        if (_shown?.Song is not { } song) return;
        var (progress, lyric) = song();
        SongProgress.Visibility = Shown(progress.HasValue);
        SongProgressFill.Width = Math.Round(MusicArea.Width * Math.Clamp(progress ?? 0, 0, 1), 1);
        LyricText.Text = lyric;
        // Once a song has shown a line its place stays, so pauses in the text do not move the area.
        if (lyric.Length > 0) LyricText.Visibility = Visibility.Visible;
    }

    private void ShowDay(PrivacyScreenSnapshot snap, bool wide)
    {
        MeetingsList.ItemsSource = snap.Meetings;
        MeetingsPanel.Visibility = Shown(snap.Meetings.Count > 0);
        MeetingsPanel.Margin = new Thickness(0, 0, 0, snap.Prayers.Count > 0 ? 22 : 0);
        MoreMeetingsText.Text = $"+{snap.MoreMeetings} more";
        MoreMeetingsText.Visibility = Shown(snap.MoreMeetings > 0);
        PrayersList.ItemsSource = snap.Prayers;
        PrayerHeading.Text = snap.PrayerHeading;
        PrayersPanel.Visibility = Shown(snap.Prayers.Count > 0);
        DayArea.Visibility = Shown(wide && (snap.Meetings.Count > 0 || snap.Prayers.Count > 0));
    }

    private void ShowNotifications(PrivacyScreenSnapshot snap)
    {
        var notifs = snap.Notifications.AtMost(_layout.MaxCards);
        bool counts = snap.Detail == PrivacyScreenNotificationDetail.CountsOnly;
        double badgeIconSize = _metrics.BadgeFontSize + 1.5, cardIconSize = _metrics.CardMetaFontSize + 1.5;
        NotificationsPanel.Visibility = Shown(notifs.HasAny);
        NotificationBadgesList.ItemsSource = counts
            ? notifs.Badges.Select(b => new PrivacyBadgeVm(b.DisplayText, CreateTintedNavIcon(b.Source, b.AccentHex), badgeIconSize, _metrics.BadgeFontSize)).ToList()
            : null;
        NotificationBadgesList.Visibility = Shown(counts);
        NotificationCardsList.ItemsSource = counts
            ? null
            : notifs.Cards.Select(c => new PrivacyCardVm(c.AppLabel, c.SenderOrTitle, c.Preview, c.TimeText,
                CreateTintedNavIcon(c.Source, c.AccentHex), cardIconSize, CardWidth, _metrics.CardFontSize, _metrics.CardMetaFontSize,
                Shown(c.HasPreview))).ToList();
        NotificationCardsList.Visibility = Shown(!counts && notifs.Cards.Count > 0);
        OverflowCountText.Text = notifs.OverflowText;
        OverflowCountText.Visibility = Shown(!counts && notifs.OverflowCount > 0);
    }

    private static string BuildFingerprint(PrivacyScreenSnapshot snap)
    {
        var sb = new StringBuilder();
        sb.Append(snap.WeatherInfo?.IconKind).Append('|').Append(snap.WeatherText).Append('|').Append(snap.WeatherDetails).Append('|').Append(snap.PrayerText).Append('|')
          .Append(snap.MeetingText).Append('|').Append(snap.MediaText).Append('|').Append(snap.PrayerHeading).Append('|')
          .Append(snap.MoreMeetings).Append('|').Append((int)snap.Detail).Append('|').Append(snap.Notifications.OverflowCount);
        foreach (var h in snap.Hours) sb.Append('|').Append(h.Time.Ticks).Append(h.IconKind).Append(h.DisplayTemp);
        foreach (var m in snap.Meetings) sb.Append('|').Append(m);
        foreach (var p in snap.Prayers) sb.Append('|').Append(p);
        foreach (var b in snap.Notifications.Badges) sb.Append('|').Append(b.Source).Append(':').Append(b.Count);
        foreach (var c in snap.Notifications.Cards) sb.Append('|').Append(c);
        return sb.ToString();
    }

    private UIElement? CreateTintedNavIcon(string source, string accentHex)
    {
        string key = source switch
        {
            "WhatsApp" or "Discord" => "NavMessage",
            "Email" => "NavMail",
            _ => "NavBell",
        };
        if (TryFindResource(key) is not System.Windows.Controls.Viewbox vb) return null;

        var brush = BrushFor(accentHex);
        if (vb.Child is System.Windows.Controls.Canvas canvas)
        {
            foreach (var path in canvas.Children.OfType<System.Windows.Shapes.Path>())
            {
                if (path.Stroke != null) path.Stroke = brush;
                if (path.Fill != null) path.Fill = brush;
            }
        }
        return vb;
    }

    private static SolidColorBrush BrushFor(string hex)
    {
        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        catch
        {
            return System.Windows.Media.Brushes.LightGray;
        }
    }

    private sealed record PrivacyBadgeVm(string DisplayText, UIElement? Icon, double IconSize, double FontSize);

    private sealed record PrivacyCardVm(
        string AppLabel,
        string SenderOrTitle,
        string Preview,
        string TimeText,
        UIElement? Icon,
        double IconSize,
        double CardWidth,
        double FontSize,
        double MetaFontSize,
        Visibility PreviewVisibility);
}
