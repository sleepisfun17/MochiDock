using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using MochiDock.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace MochiDock.Views;

/// <summary>One line of the box. <paramref name="Item"/> is what it stands for.</summary>
public sealed record QuickBoxRow(string Text, string Action, object Item, string Number = "", object? Picture = null, bool HasNumbers = false)
{
    public bool HasPicture => Picture != null;
    public string SpokenText => $"{Text}, {Action}".TrimEnd(' ', ',');
}

/// <summary>
/// A small box over the app in use, opened by a shortcut: the command box (with a text box) and the clipboard picker (without one). Arrow
/// keys choose a row, Enter or a click takes it, a number takes that row when there is no text box. Esc, or going to another window, closes it.
/// </summary>
public partial class QuickBoxWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, WDA_EXCLUDEFROMCAPTURE = 0x11;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }

    private readonly bool _hideFromCapture;
    private readonly IntPtr _usedBefore = ForegroundApp.Current;
    private MonitorScreen? _screen;
    private bool _closing;

    public ObservableCollection<QuickBoxRow> Rows { get; } = new();

    /// <summary>The text changed (only with a text box).</summary>
    public event Action<string>? Typed;
    /// <summary>Takes a row. Returns what is wrong, which is shown while the box stays open, or null to close it.</summary>
    public Func<QuickBoxRow, string?>? Take { get; set; }
    /// <summary>Off when the taken row opened another window, which must stay in front.</summary>
    public bool GiveKeyboardBack { get; set; } = true;
    /// <summary>The window that was in use when the box opened.</summary>
    public IntPtr UsedBefore => _usedBefore;

    private const double BaseWidth = 588;

    public QuickBoxWindow(string title, string? placeholder, string theme, bool hideFromCapture, double interfaceScale = 1.0)
    {
        _hideFromCapture = hideFromCapture;
        InitializeComponent();
        double scale = Math.Clamp(interfaceScale, 0.8, 2.0);
        if (Math.Abs(scale - 1.0) > 0.001)
        {
            Root.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
            Width = Math.Round(BaseWidth * scale);
        }
        ThemeService.ApplyTheme(this, theme);
        List.ItemsSource = Rows;
        Title = Heading.Text = title;
        Input.MaxLength = Core.CommandInput.MaxLength;
        Input.Visibility = placeholder == null ? Visibility.Collapsed : Visibility.Visible;
        Heading.Visibility = placeholder == null ? Visibility.Visible : Visibility.Collapsed;
        if (placeholder == null) return;
        Controls.TextBoxHint.SetText(Input, placeholder);
        System.Windows.Automation.AutomationProperties.SetName(Input, title);
    }

    /// <summary>Starts with this text, ready to be edited at its end.</summary>
    public void Fill(string text)
    {
        Input.Text = text;
        Input.CaretIndex = text.Length;
    }

    public void Show(IEnumerable<QuickBoxRow> rows, string hint)
    {
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
        List.SelectedIndex = Rows.Count > 0 ? 0 : -1;
        List.Visibility = Rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SetHint(hint);
    }

    private void SetHint(string hint)
    {
        Hint.Text = hint;
        Hint.Visibility = hint.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Opens on the display under the pointer and takes the keyboard. The shortcut that asked for it lets this process do that.</summary>
    public void Open()
    {
        _screen = GetCursorPos(out var p)
            ? MultiMonitorHelper.GetAllMonitors().Select(m => m.Screen).FirstOrDefault(s => p.X >= s.Bounds.Left && p.X < s.Bounds.Right && p.Y >= s.Bounds.Top && p.Y < s.Bounds.Bottom)
            : null;
        _screen ??= MultiMonitorHelper.GetAllMonitors().Select(m => m.Screen).FirstOrDefault(s => s.Primary);
        Show();
        Activate();
        if (Input.IsVisible) Keyboard.Focus(Input);
        else { Focusable = true; Keyboard.Focus(this); }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW));
        if (_hideFromCapture && !SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)) AppLog.Warn("QuickBox", "Could not hide the box from screen capture.");
        Place();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Place();
    }

    // Centered, in the upper part of the display, so the rows below have room to change.
    private void Place()
    {
        if (_screen is not { } screen) return;
        var area = screen.WorkingArea;
        double scale = MultiMonitorHelper.GetDpiScale(screen, this).DpiX;
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, area.Left + (int)((area.Width - Width * scale) / 2), area.Top + (int)(area.Height * 0.2), 0, 0,
            SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        CloseBox();
    }

    /// <summary>Closes the box and gives the keyboard back to the window that had it, unless another one has taken it.</summary>
    public void CloseBox()
    {
        if (_closing) return;
        _closing = true;
        if (IsActive && GiveKeyboardBack) ForegroundApp.Return(_usedBefore);
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;   // also when the window is closed some other way: Deactivated follows
        base.OnClosing(e);
    }

    private void Input_TextChanged(object sender, TextChangedEventArgs e) => Typed?.Invoke(Input.Text);

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e) => e.Handled = Press(e.Key, Keyboard.Modifiers);

    internal bool Press(Key key, ModifierKeys modifiers)
    {
        switch (key)
        {
            case Key.Escape: CloseBox(); return true;
            case Key.Enter: Choose(List.SelectedIndex); return true;
            case Key.Down: Move(1); return true;
            case Key.Up: Move(-1); return true;
            case Key.Tab: Move(modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1); return true;
        }
        if (Input.Visibility == Visibility.Visible || modifiers != ModifierKeys.None) return false;
        int number = key is >= Key.D1 and <= Key.D9 ? key - Key.D1 : key is >= Key.NumPad1 and <= Key.NumPad9 ? key - Key.NumPad1 : -1;
        if (number < 0) return false;
        Choose(number);
        return true;
    }

    private void Move(int by)
    {
        if (Rows.Count == 0) return;
        List.SelectedIndex = (List.SelectedIndex + by + Rows.Count) % Rows.Count;
        List.ScrollIntoView(List.SelectedItem);
    }

    private void Choose(int index)
    {
        if (_closing || index < 0 || index >= Rows.Count) return;
        if (Take?.Invoke(Rows[index]) is { } problem) SetHint(problem);
        else CloseBox();
    }

    private void Row_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: QuickBoxRow row }) return;
        e.Handled = true;
        Choose(Rows.IndexOf(row));
    }

    // On a move, not when a row appears or scrolls under a pointer that is resting there.
    private System.Windows.Point _pointer = new(double.NaN, double.NaN);
    private void Row_MouseMove(object sender, MouseEventArgs e)
    {
        var at = e.GetPosition(null);
        bool moved = !double.IsNaN(_pointer.X) && at != _pointer;
        _pointer = at;
        if (moved && sender is ListBoxItem { DataContext: QuickBoxRow row }) List.SelectedItem = row;
    }
}
