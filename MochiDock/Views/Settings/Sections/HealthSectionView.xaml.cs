using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using MochiDock.Core;
using MochiDock.Services;
using Button = System.Windows.Controls.Button;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// Health page: one row per integration (state dot, name, detail, Open button to the section that fixes it) and a redacted
/// diagnostics report to copy. Rows are rebuilt whenever the page is shown, settings change or "Check again" finishes.
/// </summary>
public partial class HealthSectionView : SettingsSectionBase
{
    public HealthSectionView()
    {
        InitializeComponent();
    }

    protected override void LoadFromSettings() => RebuildRows();

    private void RebuildRows()
    {
        ItemsPanel.Children.Clear();
        if (ViewModel == null)
        {
            SummaryText.Text = "";
            return;
        }
        var items = ViewModel.IntegrationHealthItems();
        SummaryText.Text = IntegrationHealth.Summary(items);
        foreach (var item in items)
            ItemsPanel.Children.Add(BuildRow(item));
    }

    private static string BrushFor(HealthState state) => state switch
    {
        HealthState.Ok => "IslandPositiveBrush",
        HealthState.Attention => "IslandNegativeBrush",
        HealthState.Estimated => "IslandWarningBrush",
        _ => "IslandMutedInkBrush",
    };

    private FrameworkElement BuildRow(HealthItem item)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 10, 0) };
        dot.SetResourceReference(Shape.FillProperty, BrushFor(item.State));
        Grid.SetColumn(dot, 0);
        row.Children.Add(dot);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        info.Children.Add(new TextBlock
        {
            Text = $"{item.Name} · {IntegrationHealth.StateLabel(item.State)}",
            Style = (Style)FindResource("CardBodyText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var detail = new TextBlock { Text = item.Detail, Style = (Style)FindResource("CardCaptionText"), TextWrapping = TextWrapping.Wrap };
        detail.SetResourceReference(TextBlock.ForegroundProperty, item.State == HealthState.Attention ? "IslandNegativeBrush" : "IslandMutedInkBrush");
        info.Children.Add(detail);
        Grid.SetColumn(info, 1);
        row.Children.Add(info);

        var open = new Button
        {
            Content = item.State == HealthState.Attention ? "Fix" : "Open",
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)FindResource("ActionButton"),
            Tag = item.SectionId,
            Margin = new Thickness(0),
        };
        System.Windows.Automation.AutomationProperties.SetName(open, $"Open {item.Name} settings");
        open.Click += Open_Click;
        Grid.SetColumn(open, 2);
        row.Children.Add(open);
        return row;
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string section }) App.OpenSettings(section);
    }

    private void Check_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        if (ViewModel is not { } vm) return;
        await MochiDock.Controls.RefreshFeedback.RunAsync(CheckBtn, vm.RetryIntegrations);
        if (IsLoaded) RebuildRows();
    }, "HealthSection");

    private void CopyDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        try
        {
            System.Windows.Clipboard.SetText(ViewModel.BuildDiagnosticsReport());
            CopyStatusText.Text = "Copied.";
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", ex);
            CopyStatusText.Text = "The clipboard is busy. Try again.";
        }
    }
}
