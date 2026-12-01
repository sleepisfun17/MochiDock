using System.Security.Cryptography;
using System.Text;

namespace MochiDock.Core;

/// <summary>
/// Pure rules for Privacy Screen (soft lock): hotkey default, salted SHA-256 PIN hashing/verification, and OLED burn-in drift.
/// </summary>
public static class PrivacyScreenPolicy
{
    public const string DefaultHotkey = "Ctrl+Alt+L";
    public const int MinPinLength = 4;
    public const int MaxPinLength = 8;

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
