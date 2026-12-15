using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MochiDock.Controls;

/// <summary>
/// Shared selection indicator motion for message/app cards (replaces duplicated XAML storyboards).
/// Attach <see cref="IsSelectedProperty"/> to the card's <c>SelectionBar</c> element.
/// </summary>
public static class CardSelectionMotion
{
    public static readonly DependencyProperty IsSelectedProperty =
        DependencyProperty.RegisterAttached(
            "IsSelected",
            typeof(bool),
            typeof(CardSelectionMotion),
            new PropertyMetadata(false, OnIsSelectedChanged));

    public static bool GetIsSelected(DependencyObject obj) => (bool)obj.GetValue(IsSelectedProperty);
    public static void SetIsSelected(DependencyObject obj, bool value) => obj.SetValue(IsSelectedProperty, value);

    private static void OnIsSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement bar) return;
        bool selected = (bool)e.NewValue;

        try { Apply(bar, selected); }
        catch (InvalidOperationException ex)
        {
            // Decoration must not take the app down: WPF has refused to animate a locked transform here once.
            var t = bar.RenderTransform;
            MochiDock.Services.AppLog.Warn($"Selection motion (loaded={bar.IsLoaded}, frozen={t?.IsFrozen}, sealed={t?.IsSealed}, animations={MotionTokens.AnimationsEnabled})", ex);
            bar.BeginAnimation(UIElement.OpacityProperty, null);
            bar.Opacity = selected ? 1 : 0;
            bar.RenderTransform = new ScaleTransform(1, selected ? 1 : 0.25);
        }
    }

    private static void Apply(FrameworkElement bar, bool selected)
    {
        if (bar.RenderTransform is not ScaleTransform scale || scale.IsFrozen || scale.IsSealed)
        {
            scale = bar.RenderTransform is ScaleTransform locked ? locked.Clone() : new ScaleTransform(1, selected ? 1 : 0.25);
            bar.RenderTransform = scale;
        }

        if (!MotionTokens.AnimationsEnabled || !bar.IsLoaded)
        {
            bar.BeginAnimation(UIElement.OpacityProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            bar.Opacity = selected ? 1 : 0;
            scale.ScaleY = selected ? 1 : 0.25;
            return;
        }

        if (selected)
        {
            bar.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(1, MotionTokens.ReflowDuration) { EasingFunction = MotionTokens.EaseOut });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.25, 1, MotionTokens.ExpandDuration) { EasingFunction = MotionTokens.EaseOut });

            if (FindItemBorder(bar) is { RenderTransform: ScaleTransform existingItemScale } itemBorder)
            {
                var itemScale = existingItemScale.IsFrozen || existingItemScale.IsSealed ? existingItemScale.Clone() : existingItemScale;
                if (!ReferenceEquals(itemScale, existingItemScale)) itemBorder.RenderTransform = itemScale;
                foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                {
                    var kf = new DoubleAnimationUsingKeyFrames();
                    kf.KeyFrames.Add(new EasingDoubleKeyFrame(0.99, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
                    kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(MotionTokens.EnterDuration), MotionTokens.EaseOut));
                    itemScale.BeginAnimation(prop, kf);
                }
            }
        }
        else
        {
            bar.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, MotionTokens.ExitDuration) { EasingFunction = MotionTokens.EaseExit });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.25, MotionTokens.ExitDuration) { EasingFunction = MotionTokens.EaseExit });
        }
    }

    private static Border? FindItemBorder(DependencyObject child)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(child); p != null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is Border { Name: "ItemBorder" } border) return border;
        }
        return null;
    }
}
