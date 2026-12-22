using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using Border = System.Windows.Controls.Border;
using Path = System.Windows.Shapes.Path;
using Point = System.Windows.Point;
using RadioButton = System.Windows.Controls.RadioButton;
using UserControl = System.Windows.Controls.UserControl;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using DropShadowEffect = System.Windows.Media.Effects.DropShadowEffect;

namespace MochiDock.Views.Cards;

public partial class FxRatesCardView : UserControl
{
    private sealed class FxPairTileModel : INotifyPropertyChanged
    {
        private string _symbols = "";
        private string _label = "";
        private string _changeText = "—";
        private string _valueText = "—";
        private string? _valueToolTip;
        private MediaBrush? _changeForeground;
        private MediaBrush? _badgeBackground;

        public string Symbols { get => _symbols; set => Set(ref _symbols, value, nameof(Symbols)); }
        public string Label { get => _label; set => Set(ref _label, value, nameof(Label)); }
        public string ChangeText { get => _changeText; set => Set(ref _changeText, value, nameof(ChangeText)); }
        public string ValueText { get => _valueText; set => Set(ref _valueText, value, nameof(ValueText)); }
        public string? ValueToolTip { get => _valueToolTip; set => Set(ref _valueToolTip, value, nameof(ValueToolTip)); }
        public MediaBrush? ChangeForeground { get => _changeForeground; set => Set(ref _changeForeground, value, nameof(ChangeForeground)); }
        public MediaBrush? BadgeBackground { get => _badgeBackground; set => Set(ref _badgeBackground, value, nameof(BadgeBackground)); }

        private void Set<T>(ref T field, T value, string name)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    string[] pairs = FxPairPolicy.Normalize(null);
    readonly FxPairTileModel[] _tileModels = [new(), new(), new()];
    RadioButton[] Tiles => [Pair1, Pair2, Pair3];
    FxRatesService? owner;
    MainViewModel? alertSource;
    string pair = FxPairPolicy.Defaults[2];
    string span = "7D";
    IReadOnlyDictionary<string, MarketQuote>? marketFixture;
    string fixtureStatus = "Ready";
    DateTimeOffset? fixtureChecked;
    private MainViewModel? ViewModel => DataContext as MainViewModel;

    public FxRatesCardView()
    {
        InitializeComponent();
        for (int i = 0; i < Tiles.Length; i++) Tiles[i].Content = _tileModels[i];
        ApplyPairs(FxPairPolicy.Defaults);
        Pair3.IsChecked = true;
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        DataContextChanged += (_, _) => { if (IsLoaded) Attach(); };
        MochiDock.Services.ThemeService.RedrawOnThemeChange(this, Render);   // the chart copies theme brushes when drawn
        IsVisibleChanged += (_, _) => { owner?.SetVisible(IsVisible); if (IsVisible) Render(); };
    }

    // Used by isolated rendering fixtures without constructing application services.
    public void RenderMarkets(IReadOnlyDictionary<string, MarketQuote> quotes, string selectedPair,
        string status, DateTimeOffset? checkedAt)
    {
        marketFixture = quotes;
        fixtureStatus = status;
        fixtureChecked = checkedAt;
        SelectPair(selectedPair, false);
        Render();
    }

    /// <summary>Fixtures only: the three pairs the tiles show when no service is attached. Call before <see cref="RenderMarkets"/>.</summary>
    public void SetFixturePairs(IEnumerable<string> fixturePairs) => ApplyPairs(fixturePairs);

    // Points the three tiles at the given (normalized) pairs and keeps the selection on one of them.
    void ApplyPairs(IEnumerable<string>? requested)
    {
        pairs = FxPairPolicy.Normalize(requested);
        if (Pair1 is null) return;
        var tiles = Tiles;
        for (int i = 0; i < tiles.Length; i++)
        {
            tiles[i].Tag = pairs[i];
            tiles[i].ToolTip = $"Select the {pairs[i]} trajectory";
            FxPairPolicy.TryParse(pairs[i], out var baseCode, out var quoteCode);
            _tileModels[i].Symbols = FxPairPolicy.Direction(pairs[i]);
            _tileModels[i].Label = $"{baseCode} / {quoteCode}";
        }
        if (!pairs.Contains(pair)) pair = pairs[2];
    }

    void Attach()
    {
        Detach();
        alertSource = ViewModel;
        if (alertSource is not null) alertSource.FxAlertsChanged += AlertsChanged;
        owner = (DataContext as MainViewModel)?.Fx;
        if (owner is not null)
        {
            owner.Changed += Changed;
            ApplyPairs(owner.Pairs);
            pair = owner.SelectedPair;
            span = owner.SelectedSpan;
        }
        if (ViewModel?.Settings?.FxHistorySpan is { Length: > 0 } savedSpan)
        {
            span = savedSpan;
            owner?.SelectSpan(span);
        }
        UpdateSpanRadios();
        owner?.SetVisible(IsVisible);
        SelectPair(pair, false);
        Render();
    }

    void UpdateSpanRadios()
    {
        if (Span7DRadio != null) Span7DRadio.IsChecked = span == "7D";
        if (Span1MRadio != null) Span1MRadio.IsChecked = span == "1M";
        if (Span1YRadio != null) Span1YRadio.IsChecked = span == "1Y";
    }

    void Span_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { IsChecked: true, Tag: string selectedSpan } || selectedSpan == span) return;
        span = selectedSpan;
        owner?.SelectSpan(span);
        ViewModel?.UpdateSettings(x => x.FxHistorySpan = span);
        Render();
    }

    void Detach()
    {
        if (owner is not null)
        {
            owner.Changed -= Changed;
            owner.SetVisible(false);
        }
        owner = null;
        if (alertSource is not null) alertSource.FxAlertsChanged -= AlertsChanged;
        alertSource = null;
    }

    void Changed()
    {
        if (!Dispatcher.HasShutdownStarted)
            Dispatcher.BeginInvoke(() =>
            {
                if (!IsLoaded) return;
                // The pairs were changed in Settings: re-point the tiles and keep the selection valid.
                if (owner is not null && !owner.Pairs.SequenceEqual(pairs))
                {
                    ApplyPairs(owner.Pairs);
                    SelectPair(owner.SelectedPair, false);
                }
                Render();
            });
    }

    void Pair_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { IsChecked: true, Tag: string selected }) return;
        SelectPair(selected, IsLoaded);
    }

    void SelectPair(string selected, bool request)
    {
        if (!pairs.Contains(selected)) selected = pairs[2];
        pair = selected;
        if (Pair1 is not null)
            foreach (var tile in Tiles) tile.IsChecked = (string)tile.Tag == pair;
        ShowAlert();
        if (request)
        {
            owner?.SelectMarket(pair, span == "7D");
            if (span != "7D") owner?.SelectSpan(span);
        }
        Render();
    }

    void Refresh_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (owner is null) return;
        await MochiDock.Controls.RefreshFeedback.RunAsync(RefreshButton, async () => await owner.RefreshAsync(true));
    }, "FxRatesCard");

    // The button sets a target for the selected pair, or shows the one that is set (a click removes it).
    void ShowAlert(bool editing = false, string? problem = null)
    {
        if (AlertButton is null) return;
        var alert = ViewModel?.FxAlertFor(pair);
        AlertEditor.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        SourceText.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        AlertPrompt.Text = $"Tell me when {pair} reaches";
        AlertPrompt.Visibility = problem is null ? Visibility.Visible : Visibility.Collapsed;   // no room for both
        AlertProblem.Text = problem ?? "";
        AlertButton.Visibility = ViewModel is null ? Visibility.Collapsed : Visibility.Visible;
        AlertButton.Content = editing ? "Cancel" : alert is null ? "Set alert" : $"{(alert.Above ? "Above" : "Below")} {FxAlerts.Plain(alert.Target)}  ✕";
        AlertButton.ToolTip = editing ? null : alert is null
            ? $"Get one notice when {pair} reaches a rate you choose. Rates are checked every 5 minutes while this card is open, else every 30."
            : $"You get one notice when {pair} {(alert.Above ? "rises" : "falls")} to {FxAlerts.Plain(alert.Target)}. Click to remove it.";
    }

    bool EditingAlert => AlertEditor.Visibility == Visibility.Visible;

    void Alert_Click(object sender, RoutedEventArgs e)
    {
        if (EditingAlert) { ShowAlert(); return; }
        if (ViewModel?.FxAlertFor(pair) is not null) { ViewModel.RemoveFxAlert(pair); ShowAlert(); return; }
        AlertBox.Clear();
        ShowAlert(editing: true);
        AlertBox.Focus();
    }

    void SetAlert_Click(object sender, RoutedEventArgs e) => SetAlert();

    void AlertBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { SetAlert(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Escape) { ShowAlert(); e.Handled = true; }
    }

    void SetAlert()
    {
        if (ViewModel?.SetFxAlert(pair, AlertBox.Text) is { } problem) ShowAlert(editing: true, problem);
        else ShowAlert();
    }

    void AlertsChanged() { if (!EditingAlert) ShowAlert(); }

    void Chart_SizeChanged(object sender, SizeChangedEventArgs e) => DrawChart(CurrentMarkets());

    IReadOnlyDictionary<string, MarketQuote> CurrentMarkets() =>
        owner?.Markets ?? marketFixture ?? new Dictionary<string, MarketQuote>();

    MarketBar[] currentBars = [];
    Point[] currentPoints = [];
    decimal currentAvg;

    void Render()
    {
        if (Pair1 is null) return;
        UpdateSpanRadios();
        var markets = CurrentMarkets();
        for (int i = 0; i < _tileModels.Length; i++)
            UpdateTile(pairs[i], _tileModels[i], markets);

        markets.TryGetValue(pair, out var selected);
        var headerChange = selected != null ? Calculate24hDelta(selected.Value, pair, markets) : null;
        ApplyChange(HeaderTrendBadge, HeaderTrend, headerChange, true);
        string spanLabel = span switch { "1M" => "1-Month", "1Y" => "1-Year", _ => "7-Day" };
        ChartTitle.Text = $"{spanLabel} Trajectory: {pair.Replace("/", " / ")} ({FxPairPolicy.Direction(pair)})";
        DrawChart(markets);
        DrawFooter(markets, selected);
        ShowConversion(markets);
    }

    void ConvertBox_TextChanged(object sender, TextChangedEventArgs e) => ShowConversion(CurrentMarkets());

    void ConvertBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape && ConvertBox.Text.Length > 0) { ConvertBox.Clear(); e.Handled = true; }
    }

    // A number without a currency is in the first currency of the selected pair.
    void ShowConversion(IReadOnlyDictionary<string, MarketQuote> markets)
    {
        if (ConvertResult is null) return;
        bool empty = string.IsNullOrWhiteSpace(ConvertBox.Text);
        var rates = pairs.Where(markets.ContainsKey).ToDictionary(p => p, p => markets[p].Value);
        var (result, problem) = empty ? (null, "Approximate, at the rates above") : FxConverter.Convert(ConvertBox.Text, rates, pair[..3]);
        ConvertResult.Text = result ?? problem;
        ConvertResult.ToolTip = result is null ? null : result + "\nApproximate market rate. Banks, cards and money changers use their own.";
        ConvertResult.SetResourceReference(TextBlock.ForegroundProperty, result is null ? "IslandMutedInkBrush" : "IslandInkBrush");
    }

    void UpdateTile(string name, FxPairTileModel tile, IReadOnlyDictionary<string, MarketQuote> markets)
    {
        if (markets.TryGetValue(name, out var quote))
        {
            tile.ValueText = FxPairPolicy.Format(quote.Value, name);
            var change = Calculate24hDelta(quote.Value, name, markets);
            var (fgKey, bgKey) = ChangeBrushKeys(change);
            tile.ChangeText = change.HasValue
                ? change.Value.ToString("+0.0'%';-0.0'%';0.0'%'", CultureInfo.InvariantCulture)
                : "—";
            tile.ChangeForeground = TryFindResource(fgKey) as MediaBrush;
            tile.BadgeBackground = TryFindResource(bgKey) as MediaBrush;
            tile.ValueToolTip = $"1 {name[..3]} = {quote.Value.ToString(CultureInfo.InvariantCulture)} {name[4..]} · {quote.Provider}";
        }
        else
        {
            tile.ValueText = FxPairPolicy.Placeholder(name);
            tile.ChangeText = "—";
            tile.ChangeForeground = TryFindResource("IslandMutedInkBrush") as MediaBrush;
            tile.BadgeBackground = TryFindResource("IslandChipBackgroundBrush") as MediaBrush;
            tile.ValueToolTip = "Rate unavailable";
        }
    }

    static (string ForegroundKey, string BackgroundKey) ChangeBrushKeys(decimal? percent)
    {
        if (!percent.HasValue) return ("IslandMutedInkBrush", "IslandChipBackgroundBrush");
        if (percent.Value > 0) return ("IslandPositiveBrush", "IslandPositiveSubtleBrush");
        if (percent.Value < 0) return ("IslandNegativeBrush", "IslandNegativeSubtleBrush");
        return ("IslandSecondaryInkBrush", "IslandChipBackgroundBrush");
    }

    static decimal? Calculate24hDelta(decimal currentValue, string pairName, IReadOnlyDictionary<string, MarketQuote> markets) =>
        FxRatesService.Delta24h(currentValue, pairName, markets);

    static string FormatRange(decimal value, string name) => FxPairPolicy.Format(value, name);

    void ApplyChange(Border badge, TextBlock text, decimal? percent, bool header)
    {
        if (!percent.HasValue)
        {
            text.Text = header ? "— (24h)" : "—";
            text.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
            badge.SetResourceReference(Border.BackgroundProperty, "IslandChipBackgroundBrush");
            return;
        }

        var value = percent.Value;
        text.Text = value.ToString(header
            ? "+0.00'% (24h)';-0.00'% (24h)';0.00'% (24h)'"
            : "+0.0'%';-0.0'%';0.0'%'", CultureInfo.InvariantCulture);
        if (value > 0)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, "IslandPositiveBrush");
            badge.SetResourceReference(Border.BackgroundProperty, "IslandPositiveSubtleBrush");
        }
        else if (value < 0)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, "IslandNegativeBrush");
            badge.SetResourceReference(Border.BackgroundProperty, "IslandNegativeSubtleBrush");
        }
        else
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
            badge.SetResourceReference(Border.BackgroundProperty, "IslandChipBackgroundBrush");
        }
    }

    void DrawChart(IReadOnlyDictionary<string, MarketQuote> markets)
    {
        if (Chart is null) return;
        Chart.Children.Clear();
        string spanKey = span switch { "1M" => ":1M", "1Y" => ":1Y", _ => ":7D" };
        markets.TryGetValue(pair + spanKey, out var history);
        if (history is null && spanKey == ":7D") markets.TryGetValue(pair + ":1h", out history);
        if (history is null) markets.TryGetValue(pair + ":1h", out history);
        var bars = history is { Provider: "Yahoo Finance" }
            ? history.Bars.Where(b => b.Value > 0).OrderBy(b => b.At).ToArray()
            : [];
        if (bars.Length < 2 || Chart.ActualWidth < 2 || Chart.ActualHeight < 2)
        {
            string spanName = span switch { "1M" => "1-month", "1Y" => "1-year", _ => "7-day" };
            ChartRange.Text = "Low: —  ·  Avg: —  ·  High: —";
            ChartEmpty.Text = history is null ? $"Loading {spanName} trajectory…" : $"{spanName} Yahoo trajectory unavailable";
            // Loading is quiet meta text; a failed or missing trajectory reads as an error.
            ChartEmpty.SetResourceReference(TextBlock.ForegroundProperty, history is null ? "IslandMutedInkBrush" : "IslandNegativeBrush");
            ChartEmpty.Visibility = Visibility.Visible;
            if (AvgLine != null) AvgLine.Visibility = Visibility.Collapsed;
            if (AvgBadge != null) AvgBadge.Visibility = Visibility.Collapsed;
            return;
        }

        ChartEmpty.Visibility = Visibility.Collapsed;
        var low = bars.Min(b => b.Value);
        var high = bars.Max(b => b.Value);
        var avg = bars.Average(b => b.Value);
        currentAvg = avg;
        ChartRange.Text = $"Low: {FormatRange(low, pair)}  ·  Avg: {FormatRange(avg, pair)}  ·  High: {FormatRange(high, pair)}";
        var first = bars[0].At;
        var last = bars[^1].At;
        var width = Math.Max(1, Chart.ActualWidth - 16);
        var height = Math.Max(1, Chart.ActualHeight - 16);
        var range = high - low;
        Point PointFor(MarketBar bar)
        {
            var x = 8 + Array.IndexOf(bars, bar) / (double)(bars.Length - 1) * width;
            var normalized = range == 0 ? 0.5 : (double)((bar.Value - low) / range);
            return new Point(x, 8 + (1 - normalized) * height);
        }

        var avgNormalized = range == 0 ? 0.5 : (double)((avg - low) / range);
        double yAvg = 8 + (1 - avgNormalized) * height;

        if (AvgLine != null)
        {
            AvgLine.X1 = 8;
            AvgLine.X2 = width + 8;
            AvgLine.Y1 = yAvg;
            AvgLine.Y2 = yAvg;
            AvgLine.Visibility = Visibility.Visible;
        }
        if (AvgBadge != null && AvgBadgeText != null)
        {
            AvgBadgeText.Text = $"Avg {FormatRange(avg, pair)}";
            AvgBadge.Visibility = Visibility.Visible;
            Canvas.SetRight(AvgBadge, 8);
            Canvas.SetTop(AvgBadge, Math.Clamp(yAvg - 9, 2, Math.Max(2, Chart.ActualHeight - 20)));
        }

        var points = bars.Select(PointFor).ToArray();
        currentBars = bars;
        currentPoints = points;
        ResetHover();

        var positiveBrush = (TryFindResource("IslandPositiveBrush") as SolidColorBrush) ?? new SolidColorBrush(MediaColor.FromRgb(52, 211, 153));
        var negativeBrush = (TryFindResource("IslandNegativeBrush") as SolidColorBrush) ?? new SolidColorBrush(MediaColor.FromRgb(251, 113, 133));
        var posColor = positiveBrush.Color;
        var negColor = negativeBrush.Color;

        double tAvg = Math.Clamp(yAvg / Math.Max(1.0, Chart.ActualHeight), 0.05, 0.95);
        double tGap = 0.012;
        double t1 = Math.Max(0.0, tAvg - tGap);
        double t2 = Math.Min(1.0, tAvg + tGap);

        var lineBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops = new GradientStopCollection
            {
                new GradientStop(posColor, 0.0),
                new GradientStop(posColor, t1),
                new GradientStop(negColor, t2),
                new GradientStop(negColor, 1.0)
            }
        };
        lineBrush.Freeze();

        var areaBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops = new GradientStopCollection
            {
                new GradientStop(MediaColor.FromArgb((byte)(0.28 * 255), posColor.R, posColor.G, posColor.B), 0.0),
                new GradientStop(MediaColor.FromArgb((byte)(0.08 * 255), posColor.R, posColor.G, posColor.B), t1),
                new GradientStop(MediaColor.FromArgb((byte)(0.08 * 255), negColor.R, negColor.G, negColor.B), t2),
                new GradientStop(MediaColor.FromArgb((byte)(0.20 * 255), negColor.R, negColor.G, negColor.B), 0.90),
                new GradientStop(MediaColor.FromArgb(0, negColor.R, negColor.G, negColor.B), 1.0)
            }
        };
        areaBrush.Freeze();

        bool isLatestAboveAvg = bars[^1].Value >= avg;
        var latestColor = isLatestAboveAvg ? posColor : negColor;
        var latestBrush = isLatestAboveAvg ? positiveBrush : negativeBrush;

        {
            var area = new Path
            {
                Data = SmoothGeometry(points, Chart.ActualHeight, true),
                Fill = areaBrush,
                IsHitTestVisible = false
            };
            Chart.Children.Add(area);

            var line = new Path
            {
                Data = SmoothGeometry(points, Chart.ActualHeight, false),
                Stroke = lineBrush,
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Effect = new DropShadowEffect
                {
                    Color = latestColor,
                    BlurRadius = 10,
                    ShadowDepth = 0,
                    Opacity = 0.55
                },
                IsHitTestVisible = false
            };
            Chart.Children.Add(line);
        }

        var finalPoint = PointFor(bars[^1]);
        var dot = new Ellipse
        {
            Width = 7, Height = 7, StrokeThickness = 1.5,
            Fill = latestBrush,
            Stroke = (MediaBrush)TryFindResource("IslandInkBrush") ?? MediaBrushes.White,
            Effect = new DropShadowEffect
            {
                Color = latestColor,
                BlurRadius = 6,
                ShadowDepth = 0,
                Opacity = 0.85
            },
            ToolTip = $"{FxFreshness.LocalAndUtc(bars[^1].At, TimeZoneInfo.Local)} · {FxPairPolicy.Format(bars[^1].Value, pair)} · Yahoo Finance"
        };
        Canvas.SetLeft(dot, finalPoint.X - 3.5);
        Canvas.SetTop(dot, finalPoint.Y - 3.5);
        Chart.Children.Add(dot);

        // Update hover indicators with active trend color
        if (HoverDot is not null)
        {
            HoverDot.Fill = latestBrush;
            if (HoverDot.Effect is DropShadowEffect dotGlow) dotGlow.Color = latestColor;
        }
        if (HoverLine is not null)
        {
            HoverLine.Stroke = latestBrush;
        }
    }

    void Chart_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (currentBars.Length < 2 || currentPoints.Length < 2 || ChartHoverLayer is null) return;
        var pos = e.GetPosition(Chart);
        double width = Math.Max(1, Chart.ActualWidth - 16);
        double relativeX = Math.Clamp(pos.X - 8, 0, width);
        int index = Math.Clamp((int)Math.Round(relativeX / width * (currentBars.Length - 1)), 0, currentBars.Length - 1);

        var bar = currentBars[index];
        var pt = currentPoints[index];

        bool isPointAboveAvg = bar.Value >= currentAvg;
        var hoverBrush = isPointAboveAvg
            ? ((TryFindResource("IslandPositiveBrush") as SolidColorBrush) ?? new SolidColorBrush(MediaColor.FromRgb(52, 211, 153)))
            : ((TryFindResource("IslandNegativeBrush") as SolidColorBrush) ?? new SolidColorBrush(MediaColor.FromRgb(251, 113, 133)));
        var hoverColor = hoverBrush.Color;

        if (HoverLine is not null)
        {
            HoverLine.X1 = pt.X;
            HoverLine.X2 = pt.X;
            HoverLine.Y1 = 8;
            HoverLine.Y2 = Math.Max(8, Chart.ActualHeight - 8);
            HoverLine.Stroke = hoverBrush;
            HoverLine.Visibility = Visibility.Visible;
        }

        if (HoverDot is not null)
        {
            Canvas.SetLeft(HoverDot, pt.X - 3.5);
            Canvas.SetTop(HoverDot, pt.Y - 3.5);
            HoverDot.Fill = hoverBrush;
            if (HoverDot.Effect is DropShadowEffect hGlow) hGlow.Color = hoverColor;
            HoverDot.Visibility = Visibility.Visible;
        }

        if (HoverTooltip is not null && HoverDate is not null && HoverValue is not null)
        {
            string dateFmt = (span == "1M" || span == "1Y") ? "yyyy/MM/dd" : "yyyy/MM/dd HH:mm";
            HoverDate.Text = bar.At.ToLocalTime().ToString(dateFmt, CultureInfo.InvariantCulture);
            HoverValue.Text = FxPairPolicy.Format(bar.Value, pair);
            HoverTooltip.Visibility = Visibility.Visible;

            HoverTooltip.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double tipW = HoverTooltip.DesiredSize.Width;
            double tipH = HoverTooltip.DesiredSize.Height;

            double tipX = (pt.X + tipW + 14 > Chart.ActualWidth) ? pt.X - tipW - 8 : pt.X + 8;
            double tipY = Math.Clamp(pt.Y - tipH / 2, 4, Math.Max(4, Chart.ActualHeight - tipH - 4));

            Canvas.SetLeft(HoverTooltip, tipX);
            Canvas.SetTop(HoverTooltip, tipY);
        }
    }

    void Chart_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) => ResetHover();

    void ResetHover()
    {
        if (HoverLine is not null) HoverLine.Visibility = Visibility.Collapsed;
        if (HoverDot is not null) HoverDot.Visibility = Visibility.Collapsed;
        if (HoverTooltip is not null) HoverTooltip.Visibility = Visibility.Collapsed;
    }

    static Geometry SmoothGeometry(IReadOnlyList<Point> points, double bottom, bool closeArea)
    {
        var figure = new PathFigure { StartPoint = points[0], IsClosed = closeArea, IsFilled = closeArea };
        for (var i = 0; i < points.Count - 1; i++)
        {
            var p0 = points[Math.Max(0, i - 1)];
            var p1 = points[i];
            var p2 = points[i + 1];
            var p3 = points[Math.Min(points.Count - 1, i + 2)];
            var c1 = new Point(p1.X + (p2.X - p0.X) / 6, p1.Y + (p2.Y - p0.Y) / 6);
            var c2 = new Point(p2.X - (p3.X - p1.X) / 6, p2.Y - (p3.Y - p1.Y) / 6);
            figure.Segments.Add(new BezierSegment(c1, c2, p2, true));
        }
        if (closeArea)
        {
            figure.Segments.Add(new LineSegment(new Point(points[^1].X, bottom), false));
            figure.Segments.Add(new LineSegment(new Point(points[0].X, bottom), false));
        }
        return new PathGeometry([figure]);
    }

    void DrawFooter(IReadOnlyDictionary<string, MarketQuote> markets, MarketQuote? selected)
    {
        string spanKey = span switch { "1M" => ":1M", "1Y" => ":1Y", _ => ":7D" };
        markets.TryGetValue(pair + spanKey, out var history);
        if (history is null && spanKey == ":7D") markets.TryGetValue(pair + ":1h", out history);
        if (history is null) markets.TryGetValue(pair + ":1h", out history);
        var status = owner?.State.Status ?? fixtureStatus;
        var checkedAt = owner?.State.Checked ?? fixtureChecked;
        var provider = selected?.Provider ?? "Waiting for rates";
        var chartSource = history is { Provider: "Yahoo Finance" } && selected?.Provider != "Yahoo Finance"
            ? " · chart Yahoo Finance" : "";
        var now = DateTimeOffset.UtcNow;
        var zone = TimeZoneInfo.Local;
        var age = selected is null ? default : FxFreshness.Judge(selected.SourceAt, selected.FetchedAt, now, selected.Provider);
        var checkedText = checkedAt.HasValue ? FxFreshness.ShortTime(checkedAt.Value, zone, true) : "—";
        var rateText = "";
        if (selected is not null && age.ShowRateTime)
        {
            var otherDay = TimeZoneInfo.ConvertTime(selected.SourceAt, zone).Date != TimeZoneInfo.ConvertTime(now, zone).Date;
            rateText = " · rate " + FxFreshness.ShortTime(selected.SourceAt, zone, otherDay);
        }
        SourceText.Text = $"{provider}{chartSource} · checked {checkedText}{rateText}" + (age.Stale ? " · stale" : "") +
            (status is "Ready" or "Fixture" ? "" : $" · {status}");
        SourceText.ToolTip = selected is null ? "Automatic keyless FX rates" :
            $"Rate time: {FxFreshness.LocalAndUtc(selected.SourceAt, zone)}\n" +
            (checkedAt.HasValue ? $"Checked: {FxFreshness.LocalAndUtc(checkedAt.Value, zone)}\n" : "") +
            "Indicative rates; bank and remittance spreads may differ.";
    }
}
