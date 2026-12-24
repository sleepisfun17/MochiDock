using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MochiDock.Core;

public enum PrivacyScreenSize { Small, Medium, Large }

public enum PrivacyScreenNotificationDetail { CountsOnly, SenderAndTitle, FullPreview }

public sealed record PrivacyScreenScaleMetrics(
    double MascotWidth,
    double MascotHeight,
    double ClockFontSize,
    double DateFontSize,
    double InfoFontSize,
    double CardWidth,
    double CardFontSize,
    double CardMetaFontSize,
    double BadgeFontSize);

public sealed record PrivacyNotificationInput(
    string Source,
    string AppLabel,
    string SenderOrTitle,
    string Preview,
    DateTime Timestamp,
    string AccentHex);

public sealed record PrivacyScreenBadgeCount(string Source, string Label, int Count, string AccentHex)
{
    public string DisplayText => $"{Label} · {Count}";
}

public sealed record PrivacyScreenNotificationCard(
    string Source,
    string AppLabel,
    string SenderOrTitle,
    string Preview,
    string TimeText,
    string AccentHex)
{
    public bool HasPreview => !string.IsNullOrWhiteSpace(Preview);
}

public sealed record PrivacyScreenNotificationProjection(
    IReadOnlyList<PrivacyScreenBadgeCount> Badges,
    IReadOnlyList<PrivacyScreenNotificationCard> Cards,
    int OverflowCount)
{
    public bool HasAny => Badges.Count > 0;
    public string OverflowText => OverflowCount > 0 ? $"+{OverflowCount} more" : "";

    /// <summary>The same with no more than this many cards; the rest is counted.</summary>
    public PrivacyScreenNotificationProjection AtMost(int cards) => Cards.Count <= cards
        ? this
        : this with { Cards = Cards.Take(cards).ToList(), OverflowCount = OverflowCount + Cards.Count - cards };
}

public enum PinEntryStep { Invalid, TypeAgain, Different, Confirmed }

/// <summary>A new PIN is typed twice, because its box hides a slip of the finger.</summary>
public sealed class PinEntry
{
    private string? _first;
    public bool Confirming => _first != null;

    public PinEntryStep Next(string pin)
    {
        if (_first is not { } first)
        {
            if (!PrivacyScreenPolicy.IsValidPin(pin)) return PinEntryStep.Invalid;
            _first = pin;
            return PinEntryStep.TypeAgain;
        }
        _first = null;
        return pin == first ? PinEntryStep.Confirmed : PinEntryStep.Different;
    }

    public void Reset() => _first = null;
}

/// <summary>
/// Pure rules for Privacy Screen (soft lock): hotkey default, salted SHA-256 PIN hashing/verification,
/// OLED burn-in drift, scale metrics, and lock-screen notification projection.
/// </summary>
public static class PrivacyScreenPolicy
{
    public const string DefaultHotkey = "Ctrl+Alt+L";
    public const int MinPinLength = 4;
    public const int MaxPinLength = 8;
    public const double PinPromptDriftMaxX = 90;
    public const double PinPromptDriftMaxY = 55;
    public static readonly TimeSpan PinPromptIdleTimeout = TimeSpan.FromSeconds(15);

    public static bool ShouldAutoHidePinPrompt(TimeSpan idleFor) => idleFor >= PinPromptIdleTimeout;

    private static readonly string[] SourceOrder = { "WhatsApp", "Email", "Discord", "Apps" };

    public static PrivacyScreenSize ParseSize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return PrivacyScreenSize.Medium;
        return value.Trim().ToLowerInvariant() switch
        {
            "small" => PrivacyScreenSize.Small,
            "large" => PrivacyScreenSize.Large,
            _ => PrivacyScreenSize.Medium,
        };
    }

    public static string NormalizeSize(string? value) => ParseSize(value).ToString();

    /// <summary>Sizes on the privacy screen's stage. The size setting enlarges the whole stage (<see cref="PrivacyScreenLayout.Factor"/>), not single parts.</summary>
    public static PrivacyScreenScaleMetrics Metrics { get; } = new(64, 55, 44, 13.5, 12.5, 340, 12.5, 11, 11.5);

    public static PrivacyScreenNotificationDetail ParseNotificationDetail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return PrivacyScreenNotificationDetail.CountsOnly;
        return value.Trim().ToLowerInvariant() switch
        {
            "senderandtitle" or "sender" => PrivacyScreenNotificationDetail.SenderAndTitle,
            "fullpreview" or "full" => PrivacyScreenNotificationDetail.FullPreview,
            _ => PrivacyScreenNotificationDetail.CountsOnly,
        };
    }

    public static string NormalizeNotificationDetail(string? value) => ParseNotificationDetail(value).ToString();

    public static PrivacyScreenNotificationProjection BuildNotifications(
        IEnumerable<PrivacyNotificationInput> items,
        PrivacyScreenNotificationDetail detail,
        int maxCards = 4)
    {
        var list = items?.Where(i => i != null).ToList() ?? new List<PrivacyNotificationInput>();
        if (list.Count == 0)
            return new(Array.Empty<PrivacyScreenBadgeCount>(), Array.Empty<PrivacyScreenNotificationCard>(), 0);

        var grouped = list
            .GroupBy(i => string.IsNullOrWhiteSpace(i.Source) ? "Apps" : i.Source, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var badges = new List<PrivacyScreenBadgeCount>();
        foreach (string src in SourceOrder)
        {
            if (!grouped.TryGetValue(src, out var group) || group.Count == 0) continue;
            string label = src;
            string accent = group[0].AccentHex;
            badges.Add(new(src, label, group.Count, accent));
            grouped.Remove(src);
        }
        foreach (var kv in grouped)
        {
            if (kv.Value.Count == 0) continue;
            badges.Add(new(kv.Key, kv.Key, kv.Value.Count, kv.Value[0].AccentHex));
        }

        if (detail == PrivacyScreenNotificationDetail.CountsOnly || maxCards <= 0)
            return new(badges, Array.Empty<PrivacyScreenNotificationCard>(), 0);

        var cards = list
            .OrderByDescending(i => i.Timestamp)
            .Take(maxCards)
            .Select(i => new PrivacyScreenNotificationCard(
                Source: string.IsNullOrWhiteSpace(i.Source) ? "Apps" : i.Source,
                AppLabel: string.IsNullOrWhiteSpace(i.AppLabel) ? i.Source : i.AppLabel,
                SenderOrTitle: string.IsNullOrWhiteSpace(i.SenderOrTitle) ? i.AppLabel : i.SenderOrTitle.Trim(),
                Preview: detail == PrivacyScreenNotificationDetail.FullPreview ? TruncatePreview(i.Preview, 90) : "",
                TimeText: i.Timestamp == default ? "" : i.Timestamp.ToString("HH:mm", CultureInfo.InvariantCulture),
                AccentHex: i.AccentHex))
            .ToList();

        int overflow = Math.Max(0, list.Count - cards.Count);
        return new(badges, cards, overflow);
    }

    private static string TruncatePreview(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sb = new StringBuilder(Math.Min(text.Length, maxLength + 4));
        bool prevSpace = true;
        foreach (char ch in text)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace) { sb.Append(' '); prevSpace = true; }
            }
            else
            {
                sb.Append(ch);
                prevSpace = false;
            }
        }
        string clean = sb.ToString().Trim();
        if (clean.Length <= maxLength) return clean;
        return clean[..(maxLength - 1)].TrimEnd() + "…";
    }

    public static bool IsValidPin(string? pin)
    {
        if (string.IsNullOrEmpty(pin) || pin.Length < MinPinLength || pin.Length > MaxPinLength)
            return false;
        foreach (char c in pin)
        {
            if (c < '0' || c > '9') return false;
        }
        return true;
    }

    public static bool HasPin(string? storedHash) => !string.IsNullOrWhiteSpace(storedHash);

    public static string HashPin(string pin)
    {
        if (!IsValidPin(pin))
            throw new ArgumentException($"PIN must be {MinPinLength} to {MaxPinLength} digits.", nameof(pin));

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = ComputeSaltedHash(salt, pin);
        return $"v1:{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPin(string? candidate, string? storedHash)
    {
        if (string.IsNullOrEmpty(candidate) || string.IsNullOrWhiteSpace(storedHash))
            return false;

        string[] parts = storedHash.Split(':');
        if (parts.Length != 3 || !string.Equals(parts[0], "v1", StringComparison.Ordinal))
            return false;

        byte[] salt, expectedHash;
        try
        {
            salt = Convert.FromBase64String(parts[1]);
            expectedHash = Convert.FromBase64String(parts[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        byte[] actualHash = ComputeSaltedHash(salt, candidate);
        return actualHash.Length == expectedHash.Length
            && CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    public static (double X, double Y) NextDriftOffset(int step, double maxX, double maxY)
    {
        double clampedMaxX = Math.Max(0, maxX);
        double clampedMaxY = Math.Max(0, maxY);
        double angle = step * 0.85;
        double x = Math.Clamp(Math.Round(Math.Sin(angle) * clampedMaxX, 1), -clampedMaxX, clampedMaxX);
        double y = Math.Clamp(Math.Round(Math.Cos(angle * 0.7) * clampedMaxY, 1), -clampedMaxY, clampedMaxY);
        return (x, y);
    }

    private static byte[] ComputeSaltedHash(byte[] salt, string pin)
    {
        byte[] pinBytes = Encoding.UTF8.GetBytes(pin);
        byte[] combined = new byte[salt.Length + pinBytes.Length];
        Buffer.BlockCopy(salt, 0, combined, 0, salt.Length);
        Buffer.BlockCopy(pinBytes, 0, combined, salt.Length, pinBytes.Length);
        return SHA256.HashData(combined);
    }
}
