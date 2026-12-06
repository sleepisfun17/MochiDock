using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Controls;

/// <summary>Pixel offset stepper with minus/plus buttons, numeric input, unit label, and reset button.</summary>
public partial class OffsetStepper : UserControl
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(int), typeof(OffsetStepper),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((OffsetStepper)d).SyncTextFromValue()));

    public static readonly DependencyProperty StepProperty =
        DependencyProperty.Register(nameof(Step), typeof(int), typeof(OffsetStepper), new PropertyMetadata(4));

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(int), typeof(OffsetStepper), new PropertyMetadata(-500));

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(int), typeof(OffsetStepper), new PropertyMetadata(500));

    public static readonly DependencyProperty MinusToolTipProperty =
        DependencyProperty.Register(nameof(MinusToolTip), typeof(string), typeof(OffsetStepper), new PropertyMetadata("Decrease"));

    public static readonly DependencyProperty PlusToolTipProperty =
        DependencyProperty.Register(nameof(PlusToolTip), typeof(string), typeof(OffsetStepper), new PropertyMetadata("Increase"));

    public static readonly DependencyProperty InputAutomationNameProperty =
        DependencyProperty.Register(nameof(InputAutomationName), typeof(string), typeof(OffsetStepper), new PropertyMetadata("Offset in pixels"));

    public static readonly DependencyProperty DecreaseAutomationNameProperty =
        DependencyProperty.Register(nameof(DecreaseAutomationName), typeof(string), typeof(OffsetStepper), new PropertyMetadata("Decrease offset"));

    public static readonly DependencyProperty IncreaseAutomationNameProperty =
        DependencyProperty.Register(nameof(IncreaseAutomationName), typeof(string), typeof(OffsetStepper), new PropertyMetadata("Increase offset"));

    public static readonly DependencyProperty ResetAutomationNameProperty =
        DependencyProperty.Register(nameof(ResetAutomationName), typeof(string), typeof(OffsetStepper), new PropertyMetadata("Reset offset"));

    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public int Step { get => (int)GetValue(StepProperty); set => SetValue(StepProperty, value); }
    public int Minimum { get => (int)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public string MinusToolTip { get => (string)GetValue(MinusToolTipProperty); set => SetValue(MinusToolTipProperty, value); }
    public string PlusToolTip { get => (string)GetValue(PlusToolTipProperty); set => SetValue(PlusToolTipProperty, value); }
    public string InputAutomationName { get => (string)GetValue(InputAutomationNameProperty); set => SetValue(InputAutomationNameProperty, value); }
    public string DecreaseAutomationName { get => (string)GetValue(DecreaseAutomationNameProperty); set => SetValue(DecreaseAutomationNameProperty, value); }
    public string IncreaseAutomationName { get => (string)GetValue(IncreaseAutomationNameProperty); set => SetValue(IncreaseAutomationNameProperty, value); }
    public string ResetAutomationName { get => (string)GetValue(ResetAutomationNameProperty); set => SetValue(ResetAutomationNameProperty, value); }

    public event Action<int>? ValueChanged;
    public event Action<string>? ValidationChanged;

    public OffsetStepper()
    {
        InitializeComponent();
        SyncTextFromValue();
    }

    public void SyncIfNotFocused(int value)
    {
        if (ValueBox.IsKeyboardFocusWithin) return;
        Value = value;
        ValueBox.Text = value.ToString(CultureInfo.InvariantCulture);
        ValidationChanged?.Invoke("");
    }

    private void SyncTextFromValue()
    {
        if (ValueBox == null || ValueBox.IsKeyboardFocusWithin) return;
        ValueBox.Text = Value.ToString(CultureInfo.InvariantCulture);
    }

    private void ApplyAndNotify(int next)
    {
        int clamped = Math.Clamp(next, Minimum, Maximum);
        Value = clamped;
        ValueBox.Text = clamped.ToString(CultureInfo.InvariantCulture);
        ValidationChanged?.Invoke("");
        ValueChanged?.Invoke(clamped);
    }

    private void Minus_Click(object sender, RoutedEventArgs e) => ApplyAndNotify(Value - Step);
    private void Plus_Click(object sender, RoutedEventArgs e) => ApplyAndNotify(Value + Step);
    private void Reset_Click(object sender, RoutedEventArgs e) => ApplyAndNotify(0);

    private void ValueBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(ValueBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int px))
        {
            ApplyAndNotify(px);
        }
        else
        {
            ValidationChanged?.Invoke($"Enter a whole number between {Minimum} and {Maximum}.");
            ValueBox.Text = Value.ToString(CultureInfo.InvariantCulture);
        }
    }

    private void ValueBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ValueBox_LostFocus(sender, e);
        e.Handled = true;
    }
}
