using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Views;

/// <summary>
/// MochiDock-themed hover popup card for the taskbar readout blocks.
/// Mirrors <c>ModernTrayMenuStyle</c> using dynamic theme resources, fades in softly without activating or capturing mouse clicks,
/// and positions itself strictly on the taskbar's own monitor.
/// </summary>
public partial class TaskbarHoverCardWindow : Window
{
    private const double ShadowLeft = 14, ShadowTop = 10, ShadowRight = 14, ShadowBottom = 16;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x00000020, WS_EX_TOPMOST = 0x00000008;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    private string? _contentKey;
    private long _hoverAnimGen;
    private bool _isDismissing;

    public TaskbarHoverCardWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        Marshal.SetLastPInvokeError(0);
        long exStyle = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64();
        if (exStyle != 0 || Marshal.GetLastPInvokeError() == 0)
        {
            exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOPMOST;
            SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
        }
    }

    private double _appliedInterfaceScale = 1.0;

    /// <summary>Updates content if changed, reveals the card with a fade when hidden, and clamps placement inside <paramref name="monitorBounds"/>.</summary>
    public void ShowAt(TaskbarHoverInfo info, int anchorX, int taskbarTop, int taskbarBottom, MonitorRect monitorBounds, double monitorDpi, double interfaceScale = 1.0)
    {
        double clampedScale = Math.Clamp(interfaceScale, 0.8, 2.0);
        if (Math.Abs(clampedScale - _appliedInterfaceScale) > 0.001)
        {
            _appliedInterfaceScale = clampedScale;
            RootGrid.LayoutTransform = Math.Abs(clampedScale - 1.0) > 0.001
                ? new System.Windows.Media.ScaleTransform(clampedScale, clampedScale)
                : System.Windows.Media.Transform.Identity;
        }
        string rowsKey = info.Rows.Count > 0
            ? string.Join("\n", info.Rows.Select(r => $"{(int)r.Kind}:{r.Highlight}:{r.IconKey}:{(int)r.Status}:{(int)r.Level}:{r.Label}={r.Value}"))
            : "";
        string key = $"{info.Title}|{info.IconKey}|{info.HasWarning}|{rowsKey}|{string.Join("\n", info.Lines)}";
        if (!string.Equals(key, _contentKey, StringComparison.Ordinal))
        {
            _contentKey = key;
            TitleText.Text = info.Title;
            WarnBadge.Visibility = info.HasWarning ? Visibility.Visible : Visibility.Collapsed;

            object? icon = System.Windows.Application.Current?.TryFindResource(info.IconKey);
            if (icon is FrameworkElement fe)
            {
                fe.Width = 14;
                fe.Height = 14;
            }
            IconHost.Content = icon;

            LinesHost.Children.Clear();
            if (info.Rows.Count > 0)
            {
                foreach (var row in info.Rows)
                    LinesHost.Children.Add(BuildRowElement(row));
            }
            else
            {
                foreach (string line in info.Lines)
                {
                    var tb = new TextBlock
                    {
                        Text = line,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 1, 0, 1),
                    };
                    tb.SetResourceReference(TextBlock.ForegroundProperty, "IslandInkBrush");
                    tb.SetResourceReference(TextBlock.FontFamilyProperty, "IslandUiFont");
                    tb.SetResourceReference(TextBlock.FontWeightProperty, "IslandBodyWeight");
                    LinesHost.Children.Add(tb);
                }
            }
        }

        bool wasVisible = IsVisible;
        bool wasDismissing = _isDismissing;
        _isDismissing = false;
        ++_hoverAnimGen;
        if (!wasVisible)
        {
            RootGrid.BeginAnimation(OpacityProperty, null);
            RootGrid.Opacity = 0;
            Show();
        }
        else if (wasDismissing)
        {
            double currentOpacity = RootGrid.Opacity;
            RootGrid.BeginAnimation(OpacityProperty, null);
            RootGrid.Opacity = currentOpacity;
        }

        UpdateLayout();

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        double scale = monitorDpi > 0 ? monitorDpi / 96.0 : 1.0;
        (int padL, int padT, int winW, int winH) = MeasurePhysicalWindow(hwnd, scale);
        int gapPx = (int)Math.Round(6 * scale);

        PositionOnMonitor(hwnd, anchorX, taskbarTop, taskbarBottom, monitorBounds, padL, padT, winW, winH, gapPx, scale);

        // If moving across different-DPI monitors caused PerMonitorV2 scaling to resize the window, re-anchor with the new size.
        if (GetWindowRect(hwnd, out var afterRect))
        {
            int newW = afterRect.Right - afterRect.Left;
            int newH = afterRect.Bottom - afterRect.Top;
            if (newW > 0 && newH > 0 && (Math.Abs(newW - winW) > 1 || Math.Abs(newH - winH) > 1))
                PositionOnMonitor(hwnd, anchorX, taskbarTop, taskbarBottom, monitorBounds, padL, padT, newW, newH, gapPx, scale);
        }

        if (!wasVisible || wasDismissing)
        {
            if (!MochiDock.Controls.MotionTokens.AnimationsEnabled)
            {
                RootGrid.Opacity = 1;
            }
            else
            {
                var fade = new DoubleAnimation(RootGrid.Opacity, 1, MochiDock.Controls.MotionTokens.PopoverInDuration)
                {
                    EasingFunction = MochiDock.Controls.MotionTokens.EaseOut,
                };
                RootGrid.BeginAnimation(OpacityProperty, fade);
            }
        }
    }

    private void PositionOnMonitor(
        IntPtr hwnd,
        int anchorX,
        int taskbarTop,
        int taskbarBottom,
        MonitorRect monitorBounds,
        int padL,
        int padT,
        int winW,
        int winH,
        int gapPx,
        double scale)
    {
        int padR = (int)Math.Round(ShadowRight * scale);
        int padB = (int)Math.Round(ShadowBottom * scale);
        int cardW = Math.Max(1, winW - padL - padR);
        int cardH = Math.Max(1, winH - padT - padB);

        var (visX, visY) = TaskbarLayout.ComputeTooltipPosition(
            anchorX,
            cardW,
            cardH,
            taskbarTop,
            taskbarBottom,
            monitorBounds.Left,
            monitorBounds.Top,
            monitorBounds.Right,
            monitorBounds.Bottom,
            gapPx);

        SetWindowPos(hwnd, HWND_TOPMOST, visX - padL, visY - padT, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    private (int PadL, int PadT, int WinW, int WinH) MeasurePhysicalWindow(IntPtr hwnd, double scale)
    {
        int padL = (int)Math.Round(ShadowLeft * scale);
        int padT = (int)Math.Round(ShadowTop * scale);
        if (GetWindowRect(hwnd, out var wr) && wr.Right > wr.Left && wr.Bottom > wr.Top)
            return (padL, padT, wr.Right - wr.Left, wr.Bottom - wr.Top);

        return (padL, padT, Math.Max(1, (int)Math.Ceiling(ActualWidth * scale)), Math.Max(1, (int)Math.Ceiling(ActualHeight * scale)));
    }

    public void Dismiss()
    {
        long gen = ++_hoverAnimGen;
        if (!IsVisible) return;
        _isDismissing = true;
        if (!MochiDock.Controls.MotionTokens.AnimationsEnabled)
        {
            _isDismissing = false;
            RootGrid.BeginAnimation(OpacityProperty, null);
            Hide();
            return;
        }
        var fade = new DoubleAnimation(0, MochiDock.Controls.MotionTokens.PopoverOutDuration)
        {
            EasingFunction = MochiDock.Controls.MotionTokens.EaseExit,
        };
        fade.Completed += (_, _) =>
        {
            if (gen != _hoverAnimGen) return;
            _isDismissing = false;
            RootGrid.BeginAnimation(OpacityProperty, null);
            if (IsVisible) Hide();
        };
        RootGrid.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>"ai:&lt;provider&gt;" draws the brand-colored logo; "ai-mono:&lt;provider&gt;" tints it with the card's text color.</summary>
    private static UIElement? BuildHeaderIcon(string? iconKey)
    {
        if (string.IsNullOrEmpty(iconKey)) return null;
        bool mono = iconKey.StartsWith("ai-mono:", StringComparison.Ordinal);
        if (!mono && !iconKey.StartsWith("ai:", StringComparison.Ordinal)) return null;
        string id = iconKey[(mono ? 8 : 3)..];
        var fallback = System.Windows.Application.Current?.TryFindResource("IslandInkBrush") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.White;
        var badge = MochiDock.Helpers.AiProviderIcons.CreateBadge(id, 14, fallback, mono, 7);
        return badge is FrameworkElement { Width: > 0 } ? badge : null;
    }

    internal static FrameworkElement BuildRowElement(TaskbarHoverRow row)
    {
        switch (row.Kind)
        {
            case TaskbarHoverRowKind.Divider:
            {
                var div = new Border { Height = 1, Opacity = 0.45, Margin = new Thickness(0, 5, 0, 5) };
                div.SetResourceReference(Border.BackgroundProperty, "IslandSubCardBorderBrush");
                return div;
            }
            case TaskbarHoverRowKind.Section:
            {
                var tb = new TextBlock { Text = row.Label, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center };
                tb.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
                tb.SetResourceReference(TextBlock.FontFamilyProperty, "IslandUiFont");
                tb.SetResourceReference(TextBlock.FontWeightProperty, "IslandSmallLabelWeight");
                if (string.IsNullOrEmpty(row.IconKey) && row.Status == TaskbarHoverStatus.None)
                {
                    tb.Margin = new Thickness(0, 1, 0, 2);
                    return tb;
                }

                // Header with an optional provider logo on the left and a colored live-status label on the right.
                var header = new Grid { Margin = new Thickness(0, 1, 0, 3) };
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                if (BuildHeaderIcon(row.IconKey) is { } icon)
                {
                    Grid.SetColumn(icon, 0);
                    header.Children.Add(icon);
                }
                Grid.SetColumn(tb, 1);
                header.Children.Add(tb);
                if (row.Status != TaskbarHoverStatus.None && row.Value.Length > 0)
                {
                    bool waiting = row.Status == TaskbarHoverStatus.Waiting;
                    var status = new TextBlock { Text = row.Value, FontSize = 10.5, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    status.SetResourceReference(TextBlock.ForegroundProperty, waiting ? "IslandWarningBrush" : "IslandPositiveBrush");
                    status.SetResourceReference(TextBlock.FontFamilyProperty, "IslandUiFont");
                    status.SetResourceReference(TextBlock.FontWeightProperty, "IslandSmallLabelWeight");
                    Grid.SetColumn(status, 2);
                    header.Children.Add(status);
                }
                return header;
            }
            case TaskbarHoverRowKind.PillAccent:
            case TaskbarHoverRowKind.PillWarning:
            {
                bool warn = row.Kind == TaskbarHoverRowKind.PillWarning;
                var border = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 3, 0, 2) };
                border.SetResourceReference(Border.BackgroundProperty, warn ? "IslandWarningSubtleBrush" : "IslandAccentSubtleBrush");
                var tb = new TextBlock { Text = row.Label, FontSize = 11, TextWrapping = TextWrapping.Wrap };
                tb.SetResourceReference(TextBlock.ForegroundProperty, warn ? "IslandWarningBrush" : "IslandAccentBrush");
                tb.SetResourceReference(TextBlock.FontFamilyProperty, "IslandUiFont");
                tb.SetResourceReference(TextBlock.FontWeightProperty, "IslandSmallLabelWeight");
                border.Child = tb;
                return border;
            }
            case TaskbarHoverRowKind.Muted:
            {
                var tb = new TextBlock { Text = row.Label, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                tb.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
                tb.SetResourceReference(TextBlock.FontFamilyProperty, "IslandUiFont");
                return tb;
            }
            default:
            {
                var grid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var label = new TextBlock
                {
                    Text = row.Label,
                    FontSize = 11.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                label.SetResourceReference(TextBlock.ForegroundProperty, row.Highlight ? "IslandAccentBrush" : "IslandSecondaryInkBrush");
                label.SetResourceReference(TextBlock.FontFamilyProperty, "IslandUiFont");
                label.SetResourceReference(TextBlock.FontWeightProperty, row.Highlight ? "IslandSmallLabelWeight" : "IslandBodyWeight");
                Grid.SetColumn(label, 0);
                grid.Children.Add(label);

                var value = new TextBlock
                {
                    Text = row.Value,
                    FontSize = 11.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                value.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
                value.SetResourceReference(TextBlock.ForegroundProperty, row.Highlight ? "IslandAccentBrush" : AirAndUv.BrushKey(row.Level));
                value.SetResourceReference(TextBlock.FontFamilyProperty, "IslandUiFont");
                value.SetResourceReference(TextBlock.FontWeightProperty, row.Highlight ? "IslandSmallStrongWeight" : "IslandSmallLabelWeight");
                Grid.SetColumn(value, 1);
                grid.Children.Add(value);

                return grid;
            }
        }
    }

    public void CloseSafely()
    {
        try
        {
            RootGrid.BeginAnimation(OpacityProperty, null);
            Close();
        }
        catch { }
    }
}
