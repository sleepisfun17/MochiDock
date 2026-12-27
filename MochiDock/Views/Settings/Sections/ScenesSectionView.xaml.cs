using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Desk scenes: the list (on or off, order) and the actions of the one being edited. Every change is saved at once.</summary>
public partial class ScenesSectionView : SettingsSectionBase
{
    /// <summary>A scene's id as the key of its card; <see cref="ReorderableCardList{TKey}"/> wants a value type.</summary>
    private readonly record struct SceneKey(string Id);

    private readonly ReorderableCardList<SceneKey> _reorder;
    private string? _editing;
    private string _listShown = "";

    public ScenesSectionView()
    {
        InitializeComponent();
        _reorder = new(this, SceneList, "MochiDock.DeskScene", (key, index) => ViewModel?.UpdateScenes(list => DeskScenes.Move(list, key.Id, index)));
        Fill(QuietCombo, [("On", "on"), ("Off", "off")]);
        Fill(ThemeCombo, [("Default", ThemePolicy.Default), ("Matcha", ThemePolicy.Matcha), ("Hojicha", ThemePolicy.Hojicha), ("Kuro Night", ThemePolicy.KuroNight), ("Penguin", ThemePolicy.Penguin)]);
        Fill(MascotCombo, Enum.GetValues<MascotKind>().Select(k => (MascotChoice.DisplayName(k), k.ToString())).Prepend(("Auto", MascotChoice.Auto)));
    }

    private DeskScene? Editing => ViewModel is { } vm ? DeskScenes.Find(vm.Settings.DeskScenes, _editing) : null;

    // ---- Filling the page ----------------------------------------------------------------------------------

    protected override void LoadFromSettings()
    {
        if (ViewModel is not { } vm) return;
        var scenes = vm.Settings.DeskScenes;
        if (Editing is null) Select(scenes.FirstOrDefault()?.Id);
        ShowList(vm, scenes);
        AddButton.IsEnabled = DuplicateButton.IsEnabled = scenes.Count < DeskScenes.MaxCount;
        AddButton.ToolTip = AddButton.IsEnabled ? null : $"Up to {DeskScenes.MaxCount} scenes";
        ListProblem.Text = vm.SceneHotkeyProblem;
        ListProblem.Visibility = vm.SceneHotkeyProblem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        Editor.Visibility = Editing is null ? Visibility.Collapsed : Visibility.Visible;
        if (Editing is not { } scene) return;
        EditorTitle.Text = scene.Name;
        SetText(IconBox, scene.Icon);
        SetText(NameBox, scene.Name);
        HotkeyBox.Text = HotkeyCapture.Display(scene.Hotkey);
        ClearHotkeyButton.IsEnabled = scene.Hotkey != null;
        SetText(VolumeBox, Number(scene.MasterVolumePercent));
        SetText(FocusBox, Number(scene.StartFocusMinutes));
        SetText(LaunchBox, string.Join(Environment.NewLine, scene.LaunchTargets));
        LaunchRow.Validation = LaunchProblem(scene.LaunchTargets);

        Fill(AudioCombo, vm.GetAudioDevices().Select(d => (d.Name, d.Id)));
        Choose(AudioCombo, scene.AudioOutputDeviceId, "Not connected now");
        Fill(BrightnessCombo, vm.Settings.BrightnessPresets.Select(p => (p.Name, p.Name)));
        Choose(BrightnessCombo, scene.MonitorBrightnessPreset, scene.MonitorBrightnessPreset + " (deleted)");
        Choose(QuietCombo, scene.QuietMode is { } quiet ? quiet ? "on" : "off" : null);
        Choose(ThemeCombo, scene.ThemeId);
        Choose(MascotCombo, scene.MascotId);
    }

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
    private static void SetText(TextBox box, string text) { if (!box.IsKeyboardFocused) box.Text = text; }

    private static void Fill(ComboBox combo, IEnumerable<(string Text, string Value)> choices)
    {
        combo.Items.Clear();
        combo.Items.Add(new ComboBoxItem { Content = "Leave unchanged" });
        foreach (var (text, value) in choices) combo.Items.Add(new ComboBoxItem { Content = text, Tag = value });
        combo.SelectedIndex = 0;
    }

    // A saved value that is not in the list (a headset that is off) is shown as such, never silently replaced.
    private static void Choose(ComboBox combo, string? value, string? missing = null)
    {
        var item = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => string.Equals(i.Tag as string, value, StringComparison.OrdinalIgnoreCase));
        if (item is null) combo.Items.Add(item = new ComboBoxItem { Content = missing ?? value, Tag = value });
        combo.SelectedItem = item;
    }

    private static string? Chosen(ComboBox combo) => (combo.SelectedItem as ComboBoxItem)?.Tag as string;

    private void Select(string? id)
    {
        if (_editing == id) return;
        _editing = id;
        TestResult.Visibility = Visibility.Collapsed;
        HotkeyRow.Validation = VolumeRow.Validation = FocusRow.Validation = LaunchRow.Validation = "";
    }

    // ---- The list ------------------------------------------------------------------------------------------

    private void ShowList(MainViewModel vm, List<DeskScene> scenes)
    {
        string look = string.Join("\n", scenes.Select(s => $"{s.Id}|{s.Icon}|{s.Name}|{s.Enabled}|{Summary(s)}|{s.Id == _editing}"));
        if (look == _listShown) return;
        _listShown = look;
        // The control that made the change is replaced by a new one; the keyboard stays on it.
        string focused = (System.Windows.Input.Keyboard.FocusedElement as FrameworkElement) is { } element && SceneList.IsAncestorOf(element) ? element.Uid : "";
        _reorder.CaptureLayout();
        SceneList.Children.Clear();
        for (int i = 0; i < scenes.Count; i++) SceneList.Children.Add(Card(vm, scenes[i], i, scenes.Count));
        _reorder.AnimateFromCaptured();
        if (focused.Length > 0) CardControls().FirstOrDefault(c => c.Uid == focused && c.IsEnabled)?.Focus();
    }

    private IEnumerable<System.Windows.Controls.Control> CardControls() =>
        SceneList.Children.OfType<Border>().SelectMany(b => ((Grid)b.Child).Children.OfType<System.Windows.Controls.Control>());

    private Border Card(MainViewModel vm, DeskScene scene, int index, int count)
    {
        string id = scene.Id;
        bool editing = id == _editing;
        var card = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5) };
        card.SetResourceReference(Border.BackgroundProperty, "IslandSubCardBackgroundBrush");
        card.SetResourceReference(Border.BorderBrushProperty, editing ? "IslandAccentBrush" : "IslandSubCardBorderBrush");

        var grid = new Grid();
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        void Place(UIElement element, int column) { Grid.SetColumn(element, column); grid.Children.Add(element); }

        var grip = new TextBlock { Text = "⋮⋮", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.SizeAll, ToolTip = "Drag to reorder" };
        grip.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
        Place(grip, 0);

        var check = new CheckBox { Style = (Style)FindResource("ModernDarkCheckBox"), IsChecked = scene.Enabled, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Uid = id + ":on", ToolTip = "Show this scene in the dock and the command box" };
        AutomationProperties.SetName(check, $"Show the {scene.Name} scene");
        check.Click += (_, _) => { bool on = check.IsChecked == true; Change(id, s => s.Enabled = on); };
        Place(check, 1);

        var name = new TextBlock { Style = (Style)FindResource("CardBodyText"), TextTrimming = TextTrimming.CharacterEllipsis };
        Emoji.SetText(name, scene.Icon.Length > 0 ? scene.Icon + " " + scene.Name : scene.Name);
        var summary = new TextBlock { Style = (Style)FindResource("CardCaptionText"), Text = Summary(scene), ToolTip = Summary(scene), TextTrimming = TextTrimming.CharacterEllipsis };
        summary.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        text.Children.Add(name);
        text.Children.Add(summary);
        Place(text, 2);

        Button Small(string content, string uid, string says, bool enabled, Action click)
        {
            var button = new Button { Style = (Style)FindResource("ActionButton"), Content = content, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = enabled, Uid = id + uid, ToolTip = says };
            AutomationProperties.SetName(button, says);
            button.Click += (_, _) => click();
            return button;
        }
        Place(Small("Edit", ":edit", $"Edit {scene.Name}" + (editing ? ", shown below" : ""), true, () => { Select(id); Refresh(); }), 3);
        foreach (var (arrow, column, step, word) in new[] { ("▲", 4, -1, "up"), ("▼", 5, 1, "down") })
        {
            var move = Small(arrow, ":" + word, $"Move {scene.Name} {word}", step < 0 ? index > 0 : index < count - 1, () => vm.UpdateScenes(list => DeskScenes.Move(list, id, index + step)));
            move.Width = 28;
            move.Padding = new Thickness(0, 3, 0, 3);
            Place(move, column);
        }

        card.Child = grid;
        _reorder.Attach(card, new SceneKey(id));
        return card;
    }

    /// <summary>What a scene changes, in a few words.</summary>
    internal static string Summary(DeskScene scene)
    {
        var parts = new List<string>();
        if (scene.AudioOutputDeviceId != null) parts.Add("audio output");
        if (scene.MasterVolumePercent is { } volume) parts.Add($"volume {volume}%");
        if (scene.MonitorBrightnessPreset is { } preset) parts.Add($"{preset} brightness");
        if (scene.QuietMode is { } quiet) parts.Add(quiet ? "quiet on" : "quiet off");
        if (scene.ThemeId != null) parts.Add("theme");
        if (scene.MascotId != null) parts.Add("mascot");
        if (scene.StartFocusMinutes is { } minutes) parts.Add($"{minutes} min focus");
        if (scene.LaunchTargets.Count > 0) parts.Add(scene.LaunchTargets.Count == 1 ? "opens 1 item" : $"opens {scene.LaunchTargets.Count} items");
        if (parts.Count == 0) return "Changes nothing yet";
        string line = string.Join(" · ", parts);
        return char.ToUpperInvariant(line[0]) + line[1..];
    }

    // ---- Changes -------------------------------------------------------------------------------------------

    private void Change(string? id, Action<DeskScene> change) => ViewModel?.UpdateScenes(list =>
    {
        if (DeskScenes.Find(list, id) is { } scene) change(scene);
    });

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        DeskScene? added = null;
        ViewModel?.UpdateScenes(list => added = DeskScenes.Add(list));
        if (added is null) return;
        Select(added.Id);
        Refresh();
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        DeskScene? copy = null;
        ViewModel?.UpdateScenes(list => copy = DeskScenes.Duplicate(list, _editing ?? ""));
        if (copy is null) return;
        Select(copy.Id);
        Refresh();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Editing is not { } scene) return;
        if (!MochiDialog.Confirm(new DialogSpec($"Delete {scene.Name}?", "Its settings and shortcut are removed. What it changed on your PC stays.", ConfirmText: "Delete", CancelText: "Cancel"), Window.GetWindow(this))) return;
        ViewModel?.UpdateScenes(list => list.RemoveAll(s => s.Id == scene.Id));
        Refresh();
    }

    private void Test_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        if (ViewModel is not { } vm || Editing is not { } scene) return;
        TestButton.IsEnabled = false;
        try
        {
            var result = await vm.Scenes.ApplySceneAsync(scene.Id);
            if (result is null || result.Cancelled || _editing != scene.Id) return;
            TestResult.Text = result.Failed.Count == 0 ? result.Notice + "." : "Could not set: " + string.Join(", ", result.Failed) + ". The rest was applied.";
            if (result.Applied == 0 && result.Failed.Count > 0) TestResult.Text = "Could not set: " + string.Join(", ", result.Failed) + ".";
            TestResult.SetResourceReference(TextBlock.ForegroundProperty, result.Failed.Count == 0 ? "IslandMutedInkBrush" : "IslandNegativeBrush");
            TestResult.Visibility = Visibility.Visible;
        }
        finally { TestButton.IsEnabled = true; }
    }, "Scenes");

    private void Choice_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || sender is not ComboBox combo) return;
        string? value = Chosen(combo);
        Change(_editing, s =>
        {
            if (combo == AudioCombo) s.AudioOutputDeviceId = value;
            else if (combo == BrightnessCombo) s.MonitorBrightnessPreset = value;
            else if (combo == QuietCombo) s.QuietMode = value is null ? null : value == "on";
            else if (combo == ThemeCombo) s.ThemeId = value;
            else if (combo == MascotCombo) s.MascotId = value;
        });
    }

    private void Text_LostFocus(object sender, RoutedEventArgs e) => Commit((TextBox)sender);

    private void Text_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        Commit((TextBox)sender);
        e.Handled = true;
    }

    // An unusable number keeps the last good one and says so; empty means "leave it alone".
    private void Commit(TextBox box)
    {
        if (Loading || Editing is not { } scene) return;
        string text = box.Text.Trim();
        if (box == NameBox)
        {
            if (text.Length == 0) { box.Text = scene.Name; return; }
            if (text != scene.Name) Change(_editing, s => s.Name = text);
        }
        else if (box == IconBox)
        {
            string icon = DeskScenes.CleanIcon(text);
            box.Text = icon;
            if (icon != scene.Icon) Change(_editing, s => s.Icon = icon);
        }
        else if (box == VolumeBox)
        {
            int? volume = null;
            if (text.Length > 0)
            {
                if (!int.TryParse(text.TrimEnd('%', ' '), NumberStyles.None, CultureInfo.InvariantCulture, out int typed) || typed > 100) { VolumeRow.Validation = "Enter a whole number from 0 to 100, or leave it empty."; return; }
                volume = typed;
            }
            VolumeRow.Validation = "";
            if (volume != scene.MasterVolumePercent) Change(_editing, s => s.MasterVolumePercent = volume);
        }
        else if (box == FocusBox)
        {
            int? minutes = FocusLengths.Parse(text, FocusLengths.MaxFocus);
            if (text.Length > 0 && minutes is null) { FocusRow.Validation = $"Enter 1 to {FocusLengths.MaxFocus} minutes, or leave it empty."; return; }
            FocusRow.Validation = "";
            if (minutes != scene.StartFocusMinutes) Change(_editing, s => s.StartFocusMinutes = minutes);
        }
        else if (box == LaunchBox) SaveTargets(box.Text.Split('\n'));
    }

    // A line that cannot be opened is kept, so it can be corrected; the row says what is wrong with it.
    private void SaveTargets(IEnumerable<string> lines)
    {
        var typed = lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var targets = DeskScenes.CleanTargets(typed);
        LaunchRow.Validation = typed.Count > DeskScenes.MaxLaunchTargets ? $"Only the first {DeskScenes.MaxLaunchTargets} lines are kept." : LaunchProblem(targets);
        if (Editing is { } scene && !targets.SequenceEqual(scene.LaunchTargets)) Change(_editing, s => s.LaunchTargets = targets);
    }

    private static string LaunchProblem(IReadOnlyList<string> targets)
    {
        for (int i = 0; i < targets.Count; i++)
            if (!LaunchTarget.TryParse(targets[i], out _, out string problem)) return $"Line {i + 1}: {problem}";
        return "";
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (Editing is not { } scene) return;
        if (scene.LaunchTargets.Count >= DeskScenes.MaxLaunchTargets) { LaunchRow.Validation = $"A scene opens up to {DeskScenes.MaxLaunchTargets} things."; return; }
        // A shortcut stays as picked: it carries its own arguments.
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose a program", Filter = "Programs and shortcuts|*.exe;*.lnk;*.url", DereferenceLinks = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) SaveTargets(scene.LaunchTargets.Append($"\"{dialog.FileName}\""));
    }

    private void Hotkey_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        string? keys = HotkeyCapture.Read(e, out string? problem);
        HotkeyRow.Validation = problem ?? "";
        if (keys is null) return;
        HotkeyBox.Text = keys;
        Change(_editing, s => s.Hotkey = keys);
    }

    private void ClearHotkey_Click(object sender, RoutedEventArgs e)
    {
        HotkeyRow.Validation = "";
        Change(_editing, s => s.Hotkey = null);
    }
}
