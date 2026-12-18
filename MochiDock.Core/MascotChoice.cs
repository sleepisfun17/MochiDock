namespace MochiDock.Core;

/// <summary>
/// Who is drawn: Mochi (the grey round mascot), Matcha Mochi (green), Hojicha Mochi (tan), Kuro (the black electric cat), Shiro (the white cat),
/// Pengu (Penguin Mochi), Usagi (bunny), Shiba (golden Shiba Inu) or Kuma (cocoa bear).
/// The mascot decides the body colours; the theme only sets the ground and the UI colours.
/// </summary>
public enum MascotKind { Mochi, MatchaMochi, HojichaMochi, Kuro, Shiro, PenguinMochi, Usagi, Shiba, Kuma, EyesOnly }

/// <summary>The Mascot setting: Auto, Mochi, MatchaMochi, HojichaMochi, Kuro, Shiro, PenguinMochi, Usagi, Shiba or Kuma. Unknown names fall back to Auto.</summary>
public static class MascotChoice
{
    public const string Auto = "Auto";
    public const string Mochi = "Mochi";
    public const string MatchaMochi = "MatchaMochi";
    public const string HojichaMochi = "HojichaMochi";
    public const string Kuro = "Kuro";
    public const string Shiro = "Shiro";
    public const string PenguinMochi = "PenguinMochi";
    public const string Usagi = "Usagi";
    public const string Shiba = "Shiba";
    public const string Kuma = "Kuma";
    public const string EyesOnly = "EyesOnly";

    public static string Normalize(string? choice)
    {
        string c = (choice ?? "").Replace(" ", "");
        if (string.Equals(c, "Penguin", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "Pengu", StringComparison.OrdinalIgnoreCase))
            return PenguinMochi;
        if (string.Equals(c, "Bunny", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "UsagiMochi", StringComparison.OrdinalIgnoreCase))
            return Usagi;
        if (string.Equals(c, "Mame", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "ShibaInu", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "ShibaMochi", StringComparison.OrdinalIgnoreCase))
            return Shiba;
        if (string.Equals(c, "Bear", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "KumaMochi", StringComparison.OrdinalIgnoreCase))
            return Kuma;
        if (string.Equals(c, "MinimalEyes", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "Minimal", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "Eyes", StringComparison.OrdinalIgnoreCase))
            return EyesOnly;
        foreach (var name in new[] { Mochi, MatchaMochi, HojichaMochi, Kuro, Shiro, PenguinMochi, Usagi, Shiba, Kuma, EyesOnly })
            if (string.Equals(c, name, StringComparison.OrdinalIgnoreCase)) return name;
        return Auto;
    }

    /// <summary>
    /// Auto is the theme's own mascot: grey Mochi on Default, Hojicha Mochi on Hojicha, Matcha Mochi on Matcha, Kuro on Kuro Night and Pengu on Penguin.
    /// Any other choice is that mascot on every theme.
    /// </summary>
    public static MascotKind Resolve(string? choice, string? theme) => Normalize(choice) switch
    {
        Mochi => MascotKind.Mochi,
        MatchaMochi => MascotKind.MatchaMochi,
        HojichaMochi => MascotKind.HojichaMochi,
        Kuro => MascotKind.Kuro,
        Shiro => MascotKind.Shiro,
        PenguinMochi => MascotKind.PenguinMochi,
        Usagi => MascotKind.Usagi,
        Shiba => MascotKind.Shiba,
        Kuma => MascotKind.Kuma,
        EyesOnly => MascotKind.EyesOnly,
        _ => ThemePolicy.Normalize(theme) switch
        {
            ThemePolicy.KuroNight => MascotKind.Kuro,
            ThemePolicy.Matcha => MascotKind.MatchaMochi,
            ThemePolicy.Hojicha => MascotKind.HojichaMochi,
            ThemePolicy.Penguin => MascotKind.PenguinMochi,
            _ => MascotKind.Mochi,
        },
    };

    /// <summary>The name people see for a mascot ("Pengu", "Matcha Mochi"...), in menus, tooltips and the Room card.</summary>
    public static string DisplayName(MascotKind kind) => kind switch
    {
        MascotKind.Kuro => "Kuro",
        MascotKind.Shiro => "Shiro",
        MascotKind.MatchaMochi => "Matcha Mochi",
        MascotKind.HojichaMochi => "Hojicha Mochi",
        MascotKind.PenguinMochi => "Pengu",
        MascotKind.Usagi => "Usagi",
        MascotKind.Shiba => "Shiba",
        MascotKind.Kuma => "Kuma",
        MascotKind.EyesOnly => "Minimal Eyes",
        _ => "Mochi",
    };

    /// <summary>True for the earless round Mochi forms (as opposed to the cats).</summary>
    public static bool IsMochi(MascotKind kind) => kind is MascotKind.Mochi or MascotKind.MatchaMochi or MascotKind.HojichaMochi or MascotKind.PenguinMochi;
}
