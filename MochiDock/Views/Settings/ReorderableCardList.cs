using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using DataObject = System.Windows.DataObject;
using DragDrop = System.Windows.DragDrop;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using Panel = System.Windows.Controls.Panel;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Settings;

/// <summary>Where a dragged card lands in a vertical list.</summary>
public static class ReorderSlots
{
    /// <summary>The gap (0 = above the first card, count = below the last) nearest to <paramref name="cursorY"/>.</summary>
    public static int InsertionSlot(double cursorY, IReadOnlyList<(double Top, double Height)> cards)
    {
        int slot = 0;
        while (slot < cards.Count && cursorY >= cards[slot].Top + cards[slot].Height / 2) slot++;
        return slot;
    }

    /// <summary>The new index of the card at <paramref name="sourceIndex"/> when dropped in <paramref name="slot"/>, or null when it would not move.</summary>
    public static int? TargetIndex(int slot, int sourceIndex) =>
        slot == sourceIndex || slot == sourceIndex + 1 ? null : slot > sourceIndex ? slot - 1 : slot;
}

/// <summary>
/// Drag reorder and slide animation for a vertical panel of cards that its owner rebuilds after every move.
/// Cards are identified by key (stored in <see cref="FrameworkElement.Tag"/>), never by reference.
/// </summary>
public sealed class ReorderableCardList<TKey> where TKey : struct
{
    private readonly UserControl _owner;
    private readonly Panel _panel;
    private readonly string _format;
    private readonly Action<TKey, int> _move;
    private readonly Dictionary<TKey, double> _captured = new();
    private bool _animationPending;

    private Border? _pressed;
    private Point _pressPoint;

    // State of the drag in progress.
    private int _sourceIndex = -1;
    private int? _targetIndex;
    private GhostAdorner? _ghost;
    private LineAdorner? _line;

    public ReorderableCardList(UserControl owner, Panel panel, string dragFormat, Action<TKey, int> move)
    {
        _owner = owner;
        _panel = panel;
        _format = dragFormat;
        _move = move;

        // The gaps between cards must be hit-testable, or the drag drops out between rows.
        _panel.Background = Brushes.Transparent;
        _owner.AllowDrop = true;
        _owner.PreviewDragEnter += OnDragOver;
        _owner.PreviewDragOver += OnDragOver;
        _owner.PreviewDragLeave += OnDragLeave;
        _owner.PreviewDrop += OnDrop;
    }

    public void Attach(Border card, TKey key)
    {
        card.Tag = key;
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _pressed = IsInsideInteractiveChild(e.OriginalSource as DependencyObject, card) ? null : card;
            _pressPoint = e.GetPosition(_owner);
        };
        card.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || !ReferenceEquals(_pressed, card)) return;
            var pos = e.GetPosition(_owner);
            if (Math.Abs(pos.X - _pressPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y - _pressPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            _pressed = null;
            Drag(card, key, pos);
        };
    }

    /// <summary>Records where the cards are. Call before rebuilding the panel.</summary>
    public void CaptureLayout()
    {
        // Several rebuilds can run before the layout pass; the first capture is the one the user saw.
        if (_animationPending) return;
        _captured.Clear();
        foreach (var card in _panel.Children.OfType<Border>())
        {
            if (card.Tag is TKey key && card.ActualHeight > 0)
                _captured[key] = VisualTreeHelper.GetOffset(card).Y;
        }
    }

    /// <summary>Slides the rebuilt cards from their captured places to the new ones.</summary>
    public void AnimateFromCaptured()
    {
        if (_animationPending || _captured.Count == 0 || !SystemParameters.ClientAreaAnimation) return;
        _animationPending = true;
        _panel.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _animationPending = false;
            _panel.UpdateLayout();
            foreach (var card in _panel.Children.OfType<Border>())
            {
                if (card.Tag is not TKey key || !_captured.TryGetValue(key, out double oldY)) continue;
                double delta = oldY - VisualTreeHelper.GetOffset(card).Y;
                if (Math.Abs(delta) < 0.5) continue;
                var shift = new TranslateTransform(0, delta);
                card.RenderTransform = shift;
                shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(delta, 0, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                });
            }
        });
    }

    private void Drag(Border card, TKey key, Point start)
    {
        _sourceIndex = _panel.Children.IndexOf(card);
        _targetIndex = null;
        var layer = AdornerLayer.GetAdornerLayer(_panel);
        var effects = DragDropEffects.None;
        try
        {
            if (layer != null)
            {
                var origin = card.TranslatePoint(new Point(0, 0), _panel);
                var grab = _owner.TranslatePoint(start, card);
                _ghost = new GhostAdorner(_panel, Snapshot(card), card.RenderSize, origin, grab.Y);
                _line = new LineAdorner(_panel);
                layer.Add(_ghost);
                layer.Add(_line);
            }
            card.Opacity = 0.45;
            card.SetResourceReference(Border.BorderBrushProperty, "IslandAccentBrush");
            effects = DragDrop.DoDragDrop(card, new DataObject(_format, key), DragDropEffects.Move);
        }
        finally
        {
            card.Opacity = 1;
            card.SetResourceReference(Border.BorderBrushProperty, "IslandSubCardBorderBrush");
            if (_ghost != null) layer?.Remove(_ghost);
            if (_line != null) layer?.Remove(_line);
            _ghost = null;
            _line = null;
            _sourceIndex = -1;
        }

        // Moved after cleanup so the rebuild never runs inside the drag loop.
        if (effects == DragDropEffects.Move && _targetIndex is { } target) _move(key, target);
        _targetIndex = null;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(_format)) return;
        e.Handled = true;
        _ghost?.MoveTo(e.GetPosition(_panel).Y);
        e.Effects = UpdateTarget(e) ? DragDropEffects.Move : DragDropEffects.None;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(_format)) return;
        e.Handled = true;
        e.Effects = UpdateTarget(e) ? DragDropEffects.Move : DragDropEffects.None;
    }

    private void OnDragLeave(object sender, DragEventArgs e)
    {
        // DragLeave also fires when crossing between children; only react to leaving the view.
        var pos = e.GetPosition(_owner);
        if (pos.X > 0 && pos.Y > 0 && pos.X < _owner.ActualWidth && pos.Y < _owner.ActualHeight) return;
        _targetIndex = null;
        _line?.Show(null);
    }

    /// <summary>Works out the slot under the cursor and marks it. False outside the list.</summary>
    private bool UpdateTarget(DragEventArgs e)
    {
        _targetIndex = null;
        var pos = e.GetPosition(_panel);
        const double slack = 12;
        var cards = _panel.Children.OfType<Border>()
            .Select(c => (Top: VisualTreeHelper.GetOffset(c).Y, Height: c.ActualHeight))
            .ToList();
        if (_sourceIndex < 0 || cards.Count == 0 || pos.X < 0 || pos.X > _panel.ActualWidth ||
            pos.Y < -slack || pos.Y > _panel.ActualHeight + slack)
        {
            _line?.Show(null);
            return false;
        }

        int slot = ReorderSlots.InsertionSlot(pos.Y, cards);
        _targetIndex = ReorderSlots.TargetIndex(slot, _sourceIndex);
        if (_targetIndex == null)
        {
            _line?.Show(null);
            return true;
        }

        double y = slot == 0 ? cards[0].Top - 2
            : slot == cards.Count ? cards[^1].Top + cards[^1].Height + 2
            : (cards[slot - 1].Top + cards[slot - 1].Height + cards[slot].Top) / 2;
        _line?.Show(y);
        return true;
    }

    private static bool IsInsideInteractiveChild(DependencyObject? source, DependencyObject card)
    {
        while (source is Visual && !ReferenceEquals(source, card))
        {
            if (source is ButtonBase) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private static ImageSource Snapshot(FrameworkElement element)
    {
        var size = element.RenderSize;
        var dpi = VisualTreeHelper.GetDpi(element);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawRectangle(new VisualBrush(element), null, new Rect(size));
        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(size.Width * dpi.DpiScaleX)),
            Math.Max(1, (int)Math.Ceiling(size.Height * dpi.DpiScaleY)),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>The picture of the held card, following the cursor vertically.</summary>
    private sealed class GhostAdorner : Adorner
    {
        private readonly System.Windows.Controls.Image _image;
        private readonly double _x;
        private readonly double _grabY;
        private double _y;

        public GhostAdorner(UIElement adorned, ImageSource picture, Size size, Point origin, double grabY) : base(adorned)
        {
            _image = new System.Windows.Controls.Image
            {
                Source = picture,
                Width = size.Width,
                Height = size.Height,
                Opacity = 0.85,
                Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 3, Opacity = 0.4 },
            };
            _x = origin.X;
            _y = origin.Y;
            _grabY = grabY;
            IsHitTestVisible = false;
            AddVisualChild(_image);
        }

        public void MoveTo(double cursorY)
        {
            _y = cursorY - _grabY;
            InvalidateArrange();
        }

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => _image;

        protected override Size MeasureOverride(Size constraint)
        {
            _image.Measure(constraint);
            return AdornedElement.RenderSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _image.Arrange(new Rect(new Point(_x, _y), new Size(_image.Width, _image.Height)));
            return finalSize;
        }
    }

    /// <summary>The 2 DIP accent line marking where the card will land.</summary>
    private sealed class LineAdorner : Adorner
    {
        private static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
            "LineBrush", typeof(Brush), typeof(LineAdorner), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        private double? _y;

        public LineAdorner(UIElement adorned) : base(adorned)
        {
            IsHitTestVisible = false;
            SetResourceReference(LineBrushProperty, "IslandAccentBrush");
        }

        public void Show(double? y)
        {
            if (_y == y) return;
            _y = y;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            if (_y is not { } y || GetValue(LineBrushProperty) is not Brush brush) return;
            context.DrawRoundedRectangle(brush, null, new Rect(0, y - 1, AdornedElement.RenderSize.Width, 2), 1, 1);
        }
    }
}
