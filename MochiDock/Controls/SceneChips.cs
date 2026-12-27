using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using Binding = System.Windows.Data.Binding;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace MochiDock.Controls;

/// <summary>
/// One row of chips, one for each desk scene that is turned on; the active one is filled. The row takes no space while there is none.
/// More chips than fit scroll sideways with the mouse wheel. Its DataContext is the <see cref="MainViewModel"/>.
/// </summary>
public sealed class SceneChips : Grid
{
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _problem = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis, Visibility = Visibility.Collapsed };
    private MainViewModel? _model;
    private string _shown = "";

    public SceneChips()
    {
        Visibility = Visibility.Collapsed;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var label = new TextBlock { Text = "Scenes", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        label.SetResourceReference(StyleProperty, "CardSectionLabel");
        Children.Add(label);

        // The 3 around the chips keep the focus ring, which is drawn outside the button, from being cut.
        var scroller = new ScrollViewer { Content = _chips, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        _chips.Margin = new Thickness(3);
        scroller.PreviewMouseWheel += (_, e) =>
        {
            if (scroller.ScrollableWidth <= 0) return;
            scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset - e.Delta / 2.0);
            e.Handled = true;
        };
        SetColumn(scroller, 1);
        Children.Add(scroller);

        _problem.SetResourceReference(StyleProperty, "CardCaptionText");
        _problem.SetResourceReference(TextBlock.ForegroundProperty, "IslandNegativeBrush");
        SetColumn(_problem, 2);
        Children.Add(_problem);

        Loaded += (_, _) => Follow(DataContext as MainViewModel);
        Unloaded += (_, _) => Follow(null);
        DataContextChanged += (_, _) => { if (IsLoaded) Follow(DataContext as MainViewModel); };
    }

    private void Follow(MainViewModel? model)
    {
        if (!ReferenceEquals(_model, model))
        {
            if (_model != null)
            {
                _model.SettingsChanged -= OnSettingsChanged;
                _model.Scenes.ActiveSceneChanged -= Refresh;
                _model.Scenes.Applied -= OnApplied;
            }
            _model = model;
            if (model != null)
            {
                model.SettingsChanged += OnSettingsChanged;
                model.Scenes.ActiveSceneChanged += Refresh;
                model.Scenes.Applied += OnApplied;
            }
            _problem.Visibility = Visibility.Collapsed;
        }
        Refresh();
    }

    private void OnSettingsChanged(SettingsApply _) => Refresh();

    // The capsule's notice is not visible while the dock is open, so what went wrong is also said here.
    private void OnApplied(DeskSceneResult result)
    {
        bool wrong = result.Failed.Count > 0 || result.Applied == 0;
        _problem.Text = wrong ? result.Notice : "";
        _problem.ToolTip = result.Failed.Count > 0 ? "Could not set: " + string.Join(", ", result.Failed) : null;
        _problem.Visibility = wrong ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Refresh()
    {
        if (_model is not { } model) return;
        var scenes = model.EnabledScenes;
        string? active = model.Scenes.ActiveSceneId;
        // Any setting raises SettingsChanged; the chips are only made again when they would look different.
        string look = string.Join("\n", scenes.Select(s => $"{s.Id}|{s.Icon}|{s.Name}|{s.Hotkey}|{s.Id == active}"));
        Visibility = scenes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (look == _shown) return;
        _shown = look;

        string? focused = _chips.Children.OfType<Button>().FirstOrDefault(b => b.IsKeyboardFocused)?.Tag as string;
        _chips.Children.Clear();
        foreach (var scene in scenes) _chips.Children.Add(Chip(scene, scene.Id == active));
        if (focused != null) _chips.Children.OfType<Button>().FirstOrDefault(b => (string)b.Tag == focused)?.Focus();
    }

    private Button Chip(DeskScene scene, bool active)
    {
        var text = new TextBlock { Style = (Style)FindResource("CardBodyText") };
        text.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Button.Foreground)) { RelativeSource = new(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        Emoji.SetText(text, scene.Icon.Length > 0 ? scene.Icon + " " + scene.Name : scene.Name);
        var chip = new Button
        {
            Style = (Style)FindResource(active ? "IslandChipDoneButtonStyle" : "IslandChipButtonStyle"),
            Content = text,
            Tag = scene.Id,
            Margin = new Thickness(0, 0, 6, 0),
            ToolTip = (active ? "Set this scene again" : "Switch to this scene") + (scene.Hotkey is { } keys ? $" ({keys})" : ""),
        };
        AutomationProperties.SetName(chip, scene.Name + " scene" + (active ? ", active" : ""));
        chip.Click += (_, _) => _model?.ApplyScene(scene.Id);
        return chip;
    }
}
