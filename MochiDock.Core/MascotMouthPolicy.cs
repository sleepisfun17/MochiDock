using System;
using System.Collections.Generic;

namespace MochiDock.Core;

/// <summary>
/// Per-mascot mouth/beak visibility rules. Each animal mascot (Kuro, Shiro, Pengu, Usagi, Shiba, Kuma) has its own independent toggle,
/// falling back to the legacy <c>ShowCatMouth</c> flag for Kuro and Shiro when no per-mascot entry is stored yet.
/// </summary>
public static class MascotMouthPolicy
{
    public static bool HasMouth(MascotKind kind) =>
        kind is MascotKind.Kuro or MascotKind.Shiro or MascotKind.PenguinMochi or MascotKind.Usagi or MascotKind.Shiba or MascotKind.Kuma;

    public static string KeyFor(MascotKind kind) => kind switch
    {
        MascotKind.Kuro => MascotChoice.Kuro,
        MascotKind.Shiro => MascotChoice.Shiro,
        MascotKind.PenguinMochi => MascotChoice.PenguinMochi,
        MascotKind.Usagi => MascotChoice.Usagi,
        MascotKind.Shiba => MascotChoice.Shiba,
        MascotKind.Kuma => MascotChoice.Kuma,
        _ => "",
    };

    public static bool ShouldShow(MascotKind kind, bool legacyShowCatMouth, IReadOnlyDictionary<string, bool>? perMascot)
    {
        if (!HasMouth(kind)) return false;
        string target = KeyFor(kind);
        if (perMascot != null)
        {
            if (perMascot.TryGetValue(target, out bool exact)) return exact;
            foreach (var (rawKey, value) in perMascot)
            {
                if (string.Equals(MascotChoice.Normalize(rawKey), target, StringComparison.OrdinalIgnoreCase))
                    return value;
            }
        }
        return kind is MascotKind.Kuro or MascotKind.Shiro ? legacyShowCatMouth : true;
    }

    public static Dictionary<string, bool> Normalize(IReadOnlyDictionary<string, bool>? raw)
    {
        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        if (raw == null) return result;
        foreach (var (key, value) in raw)
        {
            string normalized = MascotChoice.Normalize(key);
            if (normalized is MascotChoice.Kuro or MascotChoice.Shiro or MascotChoice.PenguinMochi or MascotChoice.Usagi or MascotChoice.Shiba or MascotChoice.Kuma)
                result[normalized] = value;
        }
        return result;
    }
}
