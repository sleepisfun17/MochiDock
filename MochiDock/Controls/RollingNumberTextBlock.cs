using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MochiDock.Controls;

/// <summary>
/// Vertical rolling number display for user-triggered hero values (e.g. FX rates).
/// Uses tabular numerals, clips to bounds, exposes the final value to screen readers,
/// and snaps immediately when <see cref="MotionTokens.AnimationsEnabled"/> is false.
/// </summary>
public sealed class RollingNumberTextBlock : Grid
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(RollingNumberTextBlock),
            new PropertyMetadata(string.Empty, OnTextChanged));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private readonly TextBlock _outgoing = new() { Opacity = 0, IsHitTestVisible = false };
    private readonly TextBlock _incoming = new();
    private readonly TranslateTransform _outShift = new();
    private readonly TranslateTransform _inShift = new();

    public RollingNumberTextBlock()
    {
        ClipToBounds = true;
        _outgoing.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        _incoming.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        // The app has an implicit TextBlock style (12 pt body text) that beats an inherited TextElement.FontSize, so the inner blocks
        // follow this control's own TextElement values through bindings, which an implicit style does not override.
        foreach (var block in new[] { _outgoing, _incoming })
        {
            BindToSelf(block, TextBlock.FontSizeProperty, TextElement.FontSizeProperty);
            BindToSelf(block, TextBlock.FontWeightProperty, TextElement.FontWeightProperty);
            BindToSelf(block, TextBlock.FontFamilyProperty, TextElement.FontFamilyProperty);
            BindToSelf(block, TextBlock.ForegroundProperty, TextElement.ForegroundProperty);
        }
        _outgoing.RenderTransform = _outShift;
        _incoming.RenderTransform = _inShift;
        Children.Add(_outgoing);
        Children.Add(_incoming);
    }

    private void BindToSelf(TextBlock block, DependencyProperty target, DependencyProperty source) =>
        block.SetBinding(target, new System.Windows.Data.Binding { Source = this, Path = new PropertyPath(source) });

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RollingNumberTextBlock ctrl)
            ctrl.UpdateText((string?)e.OldValue ?? "", (string?)e.NewValue ?? "");
    }

    private void UpdateText(string oldText, string newText)
    {
        AutomationProperties.SetName(this, newText);
        if (string.Equals(oldText, newText, StringComparison.Ordinal) || !IsLoaded || !MotionTokens.AnimationsEnabled || string.IsNullOrEmpty(oldText))
        {
            _outgoing.BeginAnimation(OpacityProperty, null);
            _incoming.BeginAnimation(OpacityProperty, null);
            _outShift.BeginAnimation(TranslateTransform.YProperty, null);
            _inShift.BeginAnimation(TranslateTransform.YProperty, null);
            _outgoing.Opacity = 0;
            _incoming.Opacity = 1;
            _inShift.Y = 0;
            _incoming.Text = newText;
            return;
        }

        double h = ActualHeight > 0 ? ActualHeight : 18;
        _outgoing.Text = oldText;
        _incoming.Text = newText;

        _outgoing.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, MotionTokens.ExitFastDuration) { EasingFunction = MotionTokens.EaseExit });
        _outShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -h * 0.65, MotionTokens.ExitFastDuration) { EasingFunction = MotionTokens.EaseExit });

        _incoming.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, MotionTokens.EnterDuration) { EasingFunction = MotionTokens.EaseOut });
        _inShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(h * 0.65, 0, MotionTokens.EnterDuration) { EasingFunction = MotionTokens.EaseOut });
    }
}
