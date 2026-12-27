using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.Views.Cards;

public partial class AiUsageCardView : System.Windows.Controls.UserControl
{
    private AiUsageService? _usageService;
    private bool _isScanning;
    private readonly HashSet<string> _expandedProjects = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _expandedHistory = new(StringComparer.OrdinalIgnoreCase);
    private int _historyDays = AiLimitChart.DefaultSpan;

    public AiUsageCardView()
    {
        InitializeComponent();
        Loaded += AiUsageCardView_Loaded;
        Unloaded += AiUsageCardView_Unloaded;
        IsVisibleChanged += (_, _) => _usageService?.SetVisible(IsVisible);
        // The provider rows copy theme brushes when built, so rebuild them when the theme changes.
        ThemeService.RedrawOnThemeChange(this, () => { if (_usageService != null) RenderSnapshots(_usageService.Snapshots); });
    }

    /// <summary>Height this card needs to show every provider without scrolling (header plus the provider grid); 0 until laid out.</summary>
    public double PreferredHeight { get; private set; }
    /// <summary>Raised when <see cref="PreferredHeight"/> changed, so the dock can fit the card to its list.</summary>
    public event Action? PreferredHeightChanged;

    // The grid sits in a vertical ScrollViewer, so its height is always the full height of its rows.
    private void Content_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double height = HeaderGrid.ActualHeight + HeaderGrid.Margin.Top + HeaderGrid.Margin.Bottom + LivePanel.ActualHeight + ProvidersPanel.ActualHeight;
        if (ProvidersPanel.ActualHeight <= 0 || Math.Abs(height - PreferredHeight) < 1) return;
        PreferredHeight = height;
        PreferredHeightChanged?.Invoke();
    }

    private void AiUsageCardView_Unloaded(object sender, RoutedEventArgs e)
    {
        // Polling only runs while the card is on screen; Loaded re-attaches everything.
        if (_usageService == null) return;
        _usageService.SetVisible(false);
        _usageService.Refreshed -= OnRefreshed;
        _usageService = null;
    }

    private void AiUsageCardView_Loaded(object sender, RoutedEventArgs e)
    {
        if (_usageService != null) return;

        if (DataContext is MainViewModel vm)
        {
            _usageService = vm.AiUsageService;
            if (_usageService != null)
            {
                _usageService.Refreshed += OnRefreshed;
                RenderSnapshots(_usageService.Snapshots);
                if (!_usageService.HasRefreshed)
                {
                    _ = RefreshAsync();
                }
                _usageService.SetVisible(IsVisible);
            }
        }
    }

    private void OnRefreshed()
    {
        // May be raised from the service's timer thread.
        Dispatcher.BeginInvoke(() =>
        {
            if (_usageService != null)
            {
                RenderSnapshots(_usageService.Snapshots);
                RefreshLabel.Text = $"Updated {DateTime.Now:HH:mm}";
            }
        });
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        // The button keeps its own "Updated HH:mm" label (set when the snapshots arrive); the shared helper adds the spinner and the busy state.
        await MochiDock.Controls.RefreshFeedback.RunAsync(RefreshButton, RefreshAsync, null);
    }, "AiUsageCard");

    private async Task RefreshAsync()
    {
        if (_isScanning || _usageService == null) return;
        _isScanning = true;
        RefreshLabel.Text = "Reading...";

        try
        {
            await _usageService.RefreshAllAsync();
        }
        finally
        {
            _isScanning = false;
        }
    }

    private void RenderSnapshots(IReadOnlyList<AiProviderSnapshot> snapshots)
    {
        ProvidersLeft.Children.Clear();
        ProvidersRight.Children.Clear();
        foreach (var note in ProvidersPanel.Children.OfType<TextBlock>().ToList()) ProvidersPanel.Children.Remove(note);
        double leftHeight = 0, rightHeight = 0;
        // Column width for measuring a card before it is placed (the dock is 620 wide, so about 280 before the first layout).
        double columnWidth = ProvidersPanel.ActualWidth > 0 ? ProvidersPanel.ActualWidth / 2 : 280;

        if (snapshots.Count == 0)
        {
            bool done = _usageService?.HasRefreshed == true;
            var empty = new TextBlock
            {
                Text = done
                    ? "No signed-in AI tools were found on this PC. Sign in to Claude Code, Codex, Cursor, the Gemini CLI or Copilot."
                    : "Reading usage from the AI tools signed in on this PC...",
                FontSize = 11,
                Foreground = (System.Windows.Media.Brush)FindResource("IslandMutedInkBrush"),
                Margin = new Thickness(12, 20, 12, 12),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumnSpan(empty, 2);
            ProvidersPanel.Children.Add(empty);
            return;
        }

        foreach (var p in snapshots)
        {
            var cardBorder = new Border
            {
                Background = (System.Windows.Media.Brush)FindResource("IslandSubCardBackgroundBrush"),
                BorderBrush = (System.Windows.Media.Brush)FindResource("IslandSubCardBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 8, 8)
            };

            var stack = new StackPanel();

            // Row 1: Provider Title and Status Badge
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

            var titleRow = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleRow.Children.Add(MochiDock.Helpers.AiProviderIcons.CreateBadge(
                p.ProviderId,
                15,
                (System.Windows.Media.Brush)FindResource("IslandInkBrush")));
            var titleBlock = new TextBlock
            {
                Text = p.ProviderName,
                FontWeight = (FontWeight)FindResource("IslandSmallLabelWeight"),
                FontSize = 13,
                Foreground = (System.Windows.Media.Brush)FindResource("IslandInkBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            titleRow.Children.Add(titleBlock);
            Grid.SetColumn(titleRow, 0);
            topGrid.Children.Add(titleRow);

            // Green only for a live reading; a saved reading of a closed tool (LastSeen) gets the neutral chip.
            bool live = !p.IsError && p.State != AiProviderState.LastSeen;
            var statusBadge = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Background = live ? (System.Windows.Media.Brush)FindResource("IslandChipActiveBrush") : (System.Windows.Media.Brush)FindResource("IslandControlBackgroundBrush"),
                BorderBrush = (System.Windows.Media.Brush)FindResource("IslandSubCardBorderBrush"),
                BorderThickness = new Thickness(live ? 0 : 1)
            };
            bool attention = p.State is AiProviderState.Expired or AiProviderState.Offline;
            var statusText = new TextBlock
            {
                Text = p.StatusMessage,
                FontSize = 11,
                FontWeight = (FontWeight)FindResource("IslandSmallLabelWeight"),
                Foreground = live ? (System.Windows.Media.Brush)FindResource("IslandPositiveBrush")
                    : attention ? (System.Windows.Media.Brush)FindResource("IslandWarningBrush")
                    : p.State == AiProviderState.LastSeen ? (System.Windows.Media.Brush)FindResource("IslandSecondaryInkBrush")
                    : (System.Windows.Media.Brush)FindResource("IslandMutedInkBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            statusBadge.Child = statusText;
            Grid.SetColumn(statusBadge, 1);
            topGrid.Children.Add(statusBadge);

            stack.Children.Add(topGrid);

            // Row 2: Details / Plan / Masked Account
            string detail = !string.IsNullOrEmpty(p.MaskedAccount)
                ? $"{p.Plan} · {p.MaskedAccount}"
                : p.Plan;

            var detailsText = new TextBlock
            {
                Text = string.IsNullOrEmpty(detail) ? "Plan not reported" : detail,
                FontSize = 11,
                Foreground = (System.Windows.Media.Brush)FindResource("IslandSecondaryInkBrush"),
                Margin = new Thickness(0, 3, 0, 8),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(detailsText);

            // Why a reading is missing, and what to do about it.
            if (!string.IsNullOrEmpty(p.Hint))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = p.Hint,
                    FontSize = 11,
                    Foreground = (System.Windows.Media.Brush)FindResource("IslandSecondaryInkBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }

            // Row 3: Windows (e.g. Quota progress bars)
            foreach (var win in p.Windows)
            {
                var winGrid = new Grid
                {
                    Margin = new Thickness(0, 3, 0, 3),
                    Background = System.Windows.Media.Brushes.Transparent,
                    ToolTip = AiUsageParsing.FormatQuotaTooltip(win.Label, win.UsedRatio, win.ResetsInText)
                };
                // Wide enough for the longest limit label ("Gemini, 5 hours") in the card font at 11 px.
                winGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
                winGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                winGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });

                var winLabel = new TextBlock
                {
                    Text = win.Label,
                    FontSize = 11,
                    FontWeight = (FontWeight)FindResource("IslandSmallLabelWeight"),
                    Foreground = (System.Windows.Media.Brush)FindResource("IslandInkBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(winLabel, 0);
                winGrid.Children.Add(winLabel);

                var progressBarBorder = new Border
                {
                    Height = 7,
                    CornerRadius = new CornerRadius(3.5),
                    Background = (System.Windows.Media.Brush)FindResource("IslandGaugeTrackBrush"),
                    BorderBrush = (System.Windows.Media.Brush)FindResource("IslandSubCardBorderBrush"),
                    BorderThickness = new Thickness(0.5),
                    ClipToBounds = true,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 6, 0)
                };

                double usedPct = Math.Clamp(win.UsedRatio * 100.0, 0, 100);
                double leftPct = Math.Clamp(100.0 - usedPct, 0, 100);

                // The fill is a proportion of the track (star columns), so it always spans the bar it sits in.
                var barTrack = new Grid();
                if (leftPct > 0)
                {
                    var fillGrid = new Grid();
                    fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(leftPct, 2), GridUnitType.Star) });
                    fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(100 - leftPct, 0.001), GridUnitType.Star) });
                    var barFill = new Border
                    {
                        Height = 7,
                        CornerRadius = new CornerRadius(3.5),
                        Background = leftPct <= 15 ? (System.Windows.Media.Brush)FindResource("IslandNegativeBrush")
                            : leftPct <= 35 ? (System.Windows.Media.Brush)FindResource("IslandWarningBrush")
                            : (System.Windows.Media.Brush)FindResource("IslandPositiveBrush")
                    };
                    fillGrid.Children.Add(barFill);
                    barTrack.Children.Add(fillGrid);
                }
                if (win.Pace is { } pace)
                {
                    double elapsedPct = Math.Clamp(pace.ElapsedFraction * 100.0, 0, 100);
                    double tickStart = Math.Clamp(100.0 - elapsedPct, 0, 100);
                    var tickGrid = new Grid();
                    tickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(tickStart, 0.001), GridUnitType.Star) });
                    tickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Pixel) });
                    tickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(100.0 - tickStart, 0.001), GridUnitType.Star) });
                    var tick = new Border
                    {
                        Height = 7,
                        Background = pace.IsDeficit
                            ? (System.Windows.Media.Brush)FindResource("IslandWarningBrush")
                            : (System.Windows.Media.Brush)FindResource("IslandInkBrush"),
                        Opacity = pace.IsDeficit ? 0.9 : 0.55
                    };
                    Grid.SetColumn(tick, 1);
                    tickGrid.Children.Add(tick);
                    barTrack.Children.Add(tickGrid);
                    winGrid.ToolTip = $"{winGrid.ToolTip}\nPace: {pace.Describe(DateTimeOffset.Now)}";
                }
                progressBarBorder.Child = barTrack;
                Grid.SetColumn(progressBarBorder, 1);
                winGrid.Children.Add(progressBarBorder);

                var pctStack = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Vertical,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var pctText = new TextBlock
                {
                    Text = $"{AiUsageParsing.FormatLeftPercent(leftPct)} left",
                    FontSize = 11,
                    FontWeight = (FontWeight)FindResource("IslandSmallLabelWeight"),
                    Foreground = leftPct <= 15 ? (System.Windows.Media.Brush)FindResource("IslandNegativeBrush") : (System.Windows.Media.Brush)FindResource("IslandInkBrush"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                };
                pctStack.Children.Add(pctText);

                if (!string.IsNullOrEmpty(win.ResetsInText) && win.ResetsInText != "Ready")
                {
                    var resetText = new TextBlock
                    {
                        Text = win.ResetsInText,
                        FontSize = 11,
                        Foreground = (System.Windows.Media.Brush)FindResource("IslandMutedInkBrush"),
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                    };
                    pctStack.Children.Add(resetText);
                }

                Grid.SetColumn(pctStack, 2);
                winGrid.Children.Add(pctStack);

                stack.Children.Add(winGrid);
            }

            if (!string.IsNullOrEmpty(p.TokenSummary))
            {
                bool hasBreakdown = p.ProjectBreakdown is { Count: > 0 };
                bool expanded = hasBreakdown && _expandedProjects.Contains(p.ProviderId);
                string prefix = hasBreakdown ? (expanded ? "▾ " : "▸ ") : "";
                var tokenBlock = new TextBlock
                {
                    Text = prefix + p.TokenSummary,
                    FontSize = 10.5,
                    Foreground = (System.Windows.Media.Brush)FindResource("IslandSecondaryInkBrush"),
                    Margin = new Thickness(0, 6, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                if (hasBreakdown)
                {
                    tokenBlock.Cursor = System.Windows.Input.Cursors.Hand;
                    tokenBlock.ToolTip = "Click to show or hide top projects (7d)";
                    string providerId = p.ProviderId;
                    tokenBlock.MouseLeftButtonUp += (_, _) =>
                    {
                        if (!_expandedProjects.Add(providerId)) _expandedProjects.Remove(providerId);
                        if (_usageService != null) RenderSnapshots(_usageService.Snapshots);
                    };
                }
                stack.Children.Add(tokenBlock);

                if (expanded && p.ProjectBreakdown is { Count: > 0 } rows)
                {
                    foreach (var row in rows)
                    {
                        var projGrid = new Grid { Margin = new Thickness(8, 2, 0, 0) };
                        projGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        projGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
                        var nameBlock = new TextBlock
                        {
                            Text = row.ProjectName,
                            FontSize = 10,
                            Foreground = (System.Windows.Media.Brush)FindResource("IslandMutedInkBrush"),
                            TextTrimming = TextTrimming.CharacterEllipsis
                        };
                        var valBlock = new TextBlock
                        {
                            Text = $"{row.SharePercent:0}%",
                            FontSize = 10,
                            Foreground = (System.Windows.Media.Brush)FindResource("IslandMutedInkBrush"),
                            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
                        };
                        Grid.SetColumn(nameBlock, 0);
                        Grid.SetColumn(valBlock, 1);
                        projGrid.Children.Add(nameBlock);
                        projGrid.Children.Add(valBlock);
                        stack.Children.Add(projGrid);
                    }
                }
            }

            if (!string.IsNullOrEmpty(p.LimitRatio))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = p.LimitRatio,
                    FontSize = 10.5,
                    Foreground = (System.Windows.Media.Brush)FindResource("IslandSecondaryInkBrush"),
                    Margin = new Thickness(0, 3, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = "Estimated from how your 5-hour and weekly limits moved together over the last 7 days."
                });
            }

            if (_usageService?.LimitHistory(p.ProviderId) is { Count: > 0 } history) AddHistory(stack, p.ProviderId, history);

            if (DataContext is MainViewModel vmCard && vmCard.AiAgentActivityService.ActiveSessions is { Count: > 0 } liveSessions)
            {
                var matching = liveSessions.Where(s => string.Equals(s.ProviderId, p.ProviderId, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matching.Count > 0)
                {
                    bool waiting = matching.Any(s => s.State == AiAgentState.WaitingForInput);
                    string label = waiting
                        ? $"● Waiting for input ({matching.Count})"
                        : $"● Working ({matching.Count})";
                    stack.Children.Add(new TextBlock
                    {
                        Text = label,
                        FontSize = 10.5,
                        FontWeight = (FontWeight)FindResource("IslandSmallLabelWeight"),
                        Foreground = (System.Windows.Media.Brush)FindResource(waiting ? "IslandWarningBrush" : "IslandPositiveBrush"),
                        Margin = new Thickness(0, 4, 0, 0),
                        ToolTip = string.Join("\n", matching.Select(s => $"{(s.Title.Length > 0 ? s.Title : s.SessionName.Length > 0 ? s.SessionName : s.ProviderName)}: {s.Detail}"))
                    });
                }
            }

            cardBorder.Child = stack;
            // Into the shorter column, so tall and short cards pack without gaps and the list is as short as it can be.
            cardBorder.Measure(new System.Windows.Size(columnWidth, double.PositiveInfinity));
            double cardHeight = cardBorder.DesiredSize.Height;
            if (leftHeight <= rightHeight) { ProvidersLeft.Children.Add(cardBorder); leftHeight += cardHeight; }
            else { ProvidersRight.Children.Add(cardBorder); rightHeight += cardHeight; }
        }
    }

    // "▸ Usage history": opens the chart of the saved readings under the tool's bars.
    private void AddHistory(StackPanel stack, string providerId, IReadOnlyList<(string Key, IReadOnlyList<LimitSample> Samples)> history)
    {
        bool open = _expandedHistory.Contains(providerId);
        var header = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        if (open)
        {
            var spans = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            DockPanel.SetDock(spans, Dock.Right);
            foreach (int days in AiLimitChart.Spans)
            {
                var span = TextButton(AiLimitChart.SpanLabel(days), $"Show the last {AiLimitChart.SpanLabel(days)}", () => _historyDays = days);
                span.Padding = new Thickness(6, 0, 0, 0);
                if (days == _historyDays) span.Tag = "Selected";
                spans.Children.Add(span);
            }
            header.Children.Add(spans);
        }
        var toggle = TextButton((open ? "▾ " : "▸ ") + "Usage history", "Show or hide how the 5-hour and weekly limits were used", () =>
        {
            if (!_expandedHistory.Add(providerId)) _expandedHistory.Remove(providerId);
        });
        toggle.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        System.Windows.Automation.AutomationProperties.SetName(toggle, open ? "Hide usage history" : "Show usage history");
        header.Children.Add(toggle);
        stack.Children.Add(header);
        if (!open) return;
        foreach (var (key, samples) in history)
            stack.Children.Add(new AiLimitChartView(key, samples, _historyDays, DateTimeOffset.UtcNow));
    }

    private System.Windows.Controls.Button TextButton(string text, string tip, Action click)
    {
        // The app's TextBlock style sets its own color and size, so the label follows the button by binding.
        var label = new TextBlock { Text = text };
        var button = new System.Windows.Controls.Button { Content = label, ToolTip = tip, Style = (Style)FindResource("AiTextButton") };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        foreach (var (from, to) in new[] { (ForegroundProperty, TextBlock.ForegroundProperty), (FontSizeProperty, TextBlock.FontSizeProperty), (FontWeightProperty, TextBlock.FontWeightProperty) })
            label.SetBinding(to, new System.Windows.Data.Binding(from.Name) { Source = button });
        button.Click += (_, _) =>
        {
            click();
            if (_usageService != null) RenderSnapshots(_usageService.Snapshots);
        };
        return button;
    }
}
