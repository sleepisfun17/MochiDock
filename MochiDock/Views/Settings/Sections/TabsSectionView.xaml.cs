using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using MochiDock.Core;
using MochiDock.ViewModels;
using Binding = System.Windows.Data.Binding;
using BindingMode = System.Windows.Data.BindingMode;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;
using Cursors = System.Windows.Input.Cursors;
using Orientation = System.Windows.Controls.Orientation;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Which tabs the dock shows and their order, the three currency pairs of the FX card, pinned clipboard persistence and the focus timer's lengths.</summary>
public partial class TabsSectionView : SettingsSectionBase
{
    private const string TabDragFormat = "MochiDock.HeaderTabId";

    private readonly ComboBox[] _bases;
    private readonly ComboBox[] _quotes;
    private readonly SettingRow[] _rows;

    private MainViewModel? _hookedVm;
    private readonly ReorderableCardList<HeaderTabId> _reorder;

    public TabsSectionView()
    {
        InitializeComponent();
        _reorder = new(this, TabOrderList, TabDragFormat, (id, index) => ViewModel?.MoveHeaderTabTo(id, index));
        _bases = [FxBase1, FxBase2, FxBase3];
        _quotes = [FxQuote1, FxQuote2, FxQuote3];
        _rows = [FxRow1, FxRow2, FxRow3];
        foreach (var combo in _bases.Concat(_quotes))
            foreach (var currency in FxPairPolicy.Currencies)
                combo.Items.Add(new ComboBoxItem { Content = currency.Label, Tag = currency.Code });

        Loaded += (_, _) => HookVm();
        Unloaded += (_, _) => UnhookVm();
    }

    private void HookVm()
    {
        var vm = ViewModel;
        if (ReferenceEquals(_hookedVm, vm)) return;
        UnhookVm();
        _hookedVm = vm;
        if (_hookedVm != null)
            _hookedVm.PropertyChanged += OnVmPropertyChanged;
    }

    private void UnhookVm()
    {
        if (_hookedVm != null)
        {
            _hookedVm.PropertyChanged -= OnVmPropertyChanged;
            _hookedVm = null;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.HeaderTabOrder) && ViewModel is { } vm)
            Dispatcher.BeginInvoke(() => BuildTabOrderList(vm));
    }

    private static void Select(ComboBox combo, string code) =>
        combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == code);

    private static string? Code(ComboBox combo) => (combo.SelectedItem as ComboBoxItem)?.Tag as string;

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;

        HookVm();
        BuildTabOrderList(vm);

        var pairs = vm.FxPairs;
        for (int i = 0; i < pairs.Length; i++)
        {
            FxPairPolicy.TryParse(pairs[i], out var baseCode, out var quoteCode);
            Select(_bases[i], baseCode);
            Select(_quotes[i], quoteCode);
        }

        SetText(FocusLengthBox, vm.FocusMinutes.ToString(CultureInfo.InvariantCulture));
        SetText(LongFocusBox, vm.LongFocusMinutes.ToString(CultureInfo.InvariantCulture));
        SetText(BreakLengthBox, vm.FocusBreakMinutes.ToString(CultureInfo.InvariantCulture));
        AutoBreakCheck.IsChecked = vm.Settings.AutoStartFocusBreak;
    }

    // ---- Tabs order & visibility ---------------------------------------------------------------------------

    private void BuildTabOrderList(MainViewModel vm)
    {
        _reorder.CaptureLayout();
        TabOrderList.Children.Clear();
        var order = vm.HeaderTabOrder;
        for (int i = 0; i < order.Count; i++)
            TabOrderList.Children.Add(BuildTabRow(vm, order[i], i == 0, i == order.Count - 1));
        ResetTabOrderBtn.IsEnabled = vm.IsCustomHeaderTabOrder;
        _reorder.AnimateFromCaptured();
    }

    private Border BuildTabRow(MainViewModel vm, HeaderTabId id, bool isFirst, bool isLast)
    {
        var info = HeaderTabOrder.DescriptorOf(id);

        var card = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 5),
        };
        card.SetResourceReference(Border.BackgroundProperty, "IslandSubCardBackgroundBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "IslandSubCardBorderBrush");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new Grid { VerticalAlignment = VerticalAlignment.Center };
        left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var grip = new TextBlock
        {
            Text = "⋮⋮",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            Cursor = Cursors.SizeAll,
            ToolTip = "Drag to reorder",
        };
        grip.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
        Grid.SetColumn(grip, 0);
        left.Children.Add(grip);

        var check = new CheckBox
        {
            Style = (Style)FindResource("ModernDarkCheckBox"),
            Content = info.Label,
            Width = 122,
            Margin = new Thickness(0), // the style's bottom margin would lift the label above the caption
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = info.Description,
        };
        AutomationProperties.SetName(check, $"Show {info.Label} tab");
        check.SetBinding(CheckBox.IsCheckedProperty, new Binding(info.SettingPropertyName) { Source = vm, Mode = BindingMode.TwoWay });
        Grid.SetColumn(check, 1);
        left.Children.Add(check);

        var caption = new TextBlock
        {
            Style = (Style)FindResource("CardCaptionText"),
            Text = info.Description,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 8, 0),
        };
        Grid.SetColumn(caption, 2);
        left.Children.Add(caption);

        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var up = new Button
        {
            Style = (Style)FindResource("ActionButton"),
            Content = "▲",
            Width = 28,
            Padding = new Thickness(0, 3, 0, 3),
            Margin = new Thickness(0),
            IsEnabled = !isFirst,
            ToolTip = "Move tab left / up",
        };
        AutomationProperties.SetName(up, $"Move {info.Label} up");
        up.Click += (_, _) => vm.MoveHeaderTab(id, -1);

        var down = new Button
        {
            Style = (Style)FindResource("ActionButton"),
            Content = "▼",
            Width = 28,
            Padding = new Thickness(0, 3, 0, 3),
            Margin = new Thickness(6, 0, 0, 0),
            IsEnabled = !isLast,
            ToolTip = "Move tab right / down",
        };
        AutomationProperties.SetName(down, $"Move {info.Label} down");
        down.Click += (_, _) => vm.MoveHeaderTab(id, +1);

        controls.Children.Add(up);
        controls.Children.Add(down);
        Grid.SetColumn(controls, 1);
        grid.Children.Add(controls);

        card.Child = grid;

        _reorder.Attach(card, id);

        return card;
    }

    private void ResetTabOrder_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.ResetHeaderTabOrder();

    // ---- Focus timer ---------------------------------------------------------------------------------------

    private static void SetText(TextBox box, string text) { if (!box.IsKeyboardFocused) box.Text = text; }

    private void AutoBreak_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = AutoBreakCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.AutoStartFocusBreak = on, SettingsApply.None);
    }

    private void Focus_LostFocus(object sender, RoutedEventArgs e) => CommitFocusLengths();

    private void Focus_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitFocusLengths();
        e.Handled = true;
    }

    // An invalid length keeps its last good value and does not block the others.
    private void CommitFocusLengths()
    {
        if (!IsLoaded || Loading || ViewModel is not { } vm) return;
        int Read(TextBox box, SettingRow row, int max, int lastGood)
        {
            int? minutes = FocusLengths.Parse(box.Text, max);
            row.Validation = minutes == null ? $"Use whole minutes from 1 to {max}. Keeping {lastGood}." : "";
            if (minutes is { } good) box.Text = good.ToString(CultureInfo.InvariantCulture);
            return minutes ?? lastGood;
        }
        vm.SetFocusLengths(Read(FocusLengthBox, FocusLengthRow, FocusLengths.MaxFocus, vm.FocusMinutes),
            Read(LongFocusBox, LongFocusRow, FocusLengths.MaxFocus, vm.LongFocusMinutes),
            Read(BreakLengthBox, BreakLengthRow, FocusLengths.MaxBreak, vm.FocusBreakMinutes));
    }

    // ---- FX pairs ------------------------------------------------------------------------------------------

    private void FxPair_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel is not { } vm) return;
        var pairs = vm.FxPairs;
        int row = Array.FindIndex(_bases, c => ReferenceEquals(c, sender));
        if (row < 0) row = Array.FindIndex(_quotes, c => ReferenceEquals(c, sender));
        if (row < 0) return;
        foreach (var r in _rows) r.Validation = "";
        var baseCode = Code(_bases[row]);
        var quoteCode = Code(_quotes[row]);
        if (baseCode is null || quoteCode is null) return;
        string? refusal = null;
        if (baseCode == quoteCode) refusal = "Pick two different currencies.";
        else if (pairs.Where((p, i) => i != row).Contains(FxPairPolicy.Join(baseCode, quoteCode)))
            refusal = "That pair is already shown in another tile.";
        if (refusal != null)
        {
            LoadFromSettings();   // snap back to the saved pair
            _rows[row].Validation = refusal;
            return;
        }
        pairs[row] = FxPairPolicy.Join(baseCode, quoteCode);
        vm.SetFxPairs(pairs);
    }

    // One click turns USD/JPY into JPY/USD (picking the two sides one at a time would pass through the refused USD/USD).
    private void FxSwap_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out int row) || ViewModel is not { } vm) return;
        var pairs = vm.FxPairs;
        if (row < 0 || row >= pairs.Length || !FxPairPolicy.TryParse(pairs[row], out var baseCode, out var quoteCode)) return;
        foreach (var r in _rows) r.Validation = "";
        var swapped = FxPairPolicy.Join(quoteCode, baseCode);
        if (pairs.Where((p, i) => i != row).Contains(swapped)) { _rows[row].Validation = "That pair is already shown in another tile."; return; }
        pairs[row] = swapped;
        vm.SetFxPairs(pairs);
        LoadFromSettings();
    }

    private void FxReset_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows) r.Validation = "";
        ViewModel?.SetFxPairs(FxPairPolicy.Defaults);
    }
}
