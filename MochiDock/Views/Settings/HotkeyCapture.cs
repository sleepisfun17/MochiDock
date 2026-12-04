using MochiDock.Core;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Keyboard = System.Windows.Input.Keyboard;
using KeyInterop = System.Windows.Input.KeyInterop;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace MochiDock.Views.Settings;

/// <summary>
/// Reads a shortcut from the keys pressed in a read-only shortcut box, so a shortcut is always one Windows can register. Every
/// shortcut box in Settings uses it: click the box, press the keys.
/// </summary>
public static class HotkeyCapture
{
    /// <summary>The note under every shortcut box.</summary>
    public const string Hint = "Click the box and press the keys.";

    /// <summary>
    /// The shortcut pressed, or null while only a modifier is down or when the keys cannot be a shortcut; then
    /// <paramref name="problem"/> says why (shown under the box). Tab is left alone so keyboard users can leave the box.
    /// </summary>
    public static string? Read(KeyEventArgs e, out string? problem)
    {
        problem = null;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab) return null;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin
            or Key.ImeProcessed or Key.None) return null;

        string name = KeyName(key);
        var mods = Keyboard.Modifiers;
        string? text = HotkeyParser.Format(mods.HasFlag(ModifierKeys.Control), mods.HasFlag(ModifierKeys.Alt),
            mods.HasFlag(ModifierKeys.Shift), mods.HasFlag(ModifierKeys.Windows), name);
        if (text != null) return text;

        HotkeyParser.TryParse("Ctrl+Alt+Shift+Win+" + name, out _, out var keyError);
        problem = keyError ?? (name == "S" && mods == (ModifierKeys.Alt | ModifierKeys.Shift)
            ? "Alt+Shift+S is already used by the Script reader."
            : "Include Ctrl, Alt or Win so the shortcut does not interfere with typing.");
        return null;
    }

    /// <summary>A saved shortcut as the box shows it: its normal form, or empty when it cannot be read.</summary>
    public static string Display(string? saved) => HotkeyParser.TryParse(saved, out var parsed, out _) ? parsed.Text : "";

    // Letters, F-keys and digits use their key names; punctuation keys use their character (the key's position on a US layout).
    private static string KeyName(Key key)
    {
        if (key >= Key.D0 && key <= Key.D9) return ((int)key - (int)Key.D0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        int vk = KeyInterop.VirtualKeyFromKey(key);
        return HotkeyParser.PunctuationName((uint)vk) ?? key.ToString();
    }
}
