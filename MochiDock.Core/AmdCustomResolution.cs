using System;
using System.Collections.Generic;

namespace MochiDock.Core;

/// <summary>One AMD GPU-scaled custom resolution entry stored in <c>DALNonStandardModesBCD1</c>.</summary>
public sealed record AmdCustomResolutionEntry(int Width, int Height, int RefreshRate = 0)
{
    public string AspectRatio => DisplayResolutionPolicy.GetAspectRatio(Width, Height);
    public string RefreshLabel => RefreshRate <= 0 ? "All Supported Hz" : $"{RefreshRate} Hz";
    public string ResolutionLabel => $"{Width}×{Height}";
    public string Value => $"{Width}x{Height}";
    public string Summary => $"{Width}×{Height} ({AspectRatio}) · {RefreshLabel}";
}

/// <summary>Snapshot of the original <c>DALNonStandardModesBCD1</c> registry value before MochiDock's first edit.</summary>
public sealed class AmdCustomResolutionBackup
{
    public string SubkeyName { get; set; } = "";
    public string? AdapterName { get; set; }
    public bool ValueExisted { get; set; }
    public string? OriginalBase64 { get; set; }
    public DateTimeOffset CapturedAtUtc { get; set; }
}

/// <summary>
/// Pure encoder, decoder, and validator for AMD's <c>DALNonStandardModesBCD1</c> binary registry format
/// (8 bytes per entry: 2-byte big-endian BCD width, height, refresh rate, and 2 zero padding bytes).
/// </summary>
public static class AmdCustomResolutionCodec
{
    public const string RegistryClassPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    public const string ValueName = "DALNonStandardModesBCD1";
    public const int EntryByteLength = 8;

    public const int MinWidth = 640;
    public const int MinHeight = 480;
    public const int MaxWidth = 7680;
    public const int MaxHeight = 4320;
    public const int MinRefreshRate = 24;
    public const int MaxRefreshRate = 1000;

    public static IReadOnlyList<AmdCustomResolutionEntry> Presets { get; } = new[]
    {
        new AmdCustomResolutionEntry(2304, 1440, 0),
        new AmdCustomResolutionEntry(1920, 1440, 0),
        new AmdCustomResolutionEntry(1728, 1080, 0),
    };

    public static bool IsAmdDisplayAdapter(string? providerName, string? driverDesc) =>
        (!string.IsNullOrWhiteSpace(providerName) && providerName.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase)) ||
        (!string.IsNullOrWhiteSpace(driverDesc) && driverDesc.Contains("Radeon", StringComparison.OrdinalIgnoreCase));

    public static bool IsValid(int width, int height, int refreshRate, out string? error)
    {
        if (width < MinWidth || width > MaxWidth)
        {
            error = $"Width must be between {MinWidth} and {MaxWidth}.";
            return false;
        }

        if (height < MinHeight || height > MaxHeight)
        {
            error = $"Height must be between {MinHeight} and {MaxHeight}.";
            return false;
        }

        if (refreshRate != 0 && (refreshRate < MinRefreshRate || refreshRate > MaxRefreshRate))
        {
            error = $"Refresh rate must be 0 (All Supported Hz) or between {MinRefreshRate} and {MaxRefreshRate} Hz.";
            return false;
        }

        error = null;
        return true;
    }

    public static bool IsDuplicate(IEnumerable<AmdCustomResolutionEntry> existing, AmdCustomResolutionEntry candidate)
    {
        foreach (var item in existing)
        {
            if (item.Width == candidate.Width &&
                item.Height == candidate.Height &&
                item.RefreshRate == candidate.RefreshRate)
            {
                return true;
            }
        }
        return false;
    }

    public static (byte High, byte Low) EncodeBcd16(int value)
    {
        if (value < 0 || value > 9999)
            throw new ArgumentOutOfRangeException(nameof(value), value, "BCD16 value must be between 0 and 9999.");

        int thousands = value / 1000;
        int hundreds = (value / 100) % 10;
        int tens = (value / 10) % 10;
        int ones = value % 10;

        byte high = (byte)((thousands << 4) | hundreds);
        byte low = (byte)((tens << 4) | ones);
        return (high, low);
    }

    public static bool TryDecodeBcd16(byte high, byte low, out int value)
    {
        int d3 = (high >> 4) & 0xF;
        int d2 = high & 0xF;
        int d1 = (low >> 4) & 0xF;
        int d0 = low & 0xF;

        if (d3 > 9 || d2 > 9 || d1 > 9 || d0 > 9)
        {
            value = 0;
            return false;
        }

        value = (d3 * 1000) + (d2 * 100) + (d1 * 10) + d0;
        return true;
    }

    public static byte[] EncodeEntry(AmdCustomResolutionEntry entry)
    {
        if (!IsValid(entry.Width, entry.Height, entry.RefreshRate, out var error))
            throw new ArgumentException(error, nameof(entry));

        var bytes = new byte[EntryByteLength];
        WriteEntry(entry, bytes);
        return bytes;
    }

    public static void WriteEntry(AmdCustomResolutionEntry entry, Span<byte> destination)
    {
        if (destination.Length < EntryByteLength)
            throw new ArgumentException($"Destination must be at least {EntryByteLength} bytes.", nameof(destination));

        var (wHi, wLo) = EncodeBcd16(entry.Width);
        var (hHi, hLo) = EncodeBcd16(entry.Height);
        var (rHi, rLo) = EncodeBcd16(entry.RefreshRate > 0 ? entry.RefreshRate : 0);

        destination[0] = wHi;
        destination[1] = wLo;
        destination[2] = hHi;
        destination[3] = hLo;
        destination[4] = rHi;
        destination[5] = rLo;
        destination[6] = 0x00;
        destination[7] = 0x00;
    }

    public static byte[] EncodeAll(IEnumerable<AmdCustomResolutionEntry> entries)
    {
        var list = new List<AmdCustomResolutionEntry>();
        foreach (var entry in entries)
        {
            if (!IsValid(entry.Width, entry.Height, entry.RefreshRate, out var error))
                throw new ArgumentException(error, nameof(entries));
            if (!IsDuplicate(list, entry))
                list.Add(entry);
        }

        var buffer = new byte[list.Count * EntryByteLength];
        for (int i = 0; i < list.Count; i++)
        {
            WriteEntry(list[i], buffer.AsSpan(i * EntryByteLength, EntryByteLength));
        }
        return buffer;
    }

    public static IReadOnlyList<AmdCustomResolutionEntry> DecodeAll(ReadOnlySpan<byte> data)
    {
        var result = new List<AmdCustomResolutionEntry>();
        for (int offset = 0; offset + EntryByteLength <= data.Length; offset += EntryByteLength)
        {
            var chunk = data.Slice(offset, EntryByteLength);
            if (!TryDecodeBcd16(chunk[0], chunk[1], out int width) ||
                !TryDecodeBcd16(chunk[2], chunk[3], out int height) ||
                !TryDecodeBcd16(chunk[4], chunk[5], out int refresh))
            {
                continue;
            }

            if (width == 0 || height == 0)
                continue;

            var entry = new AmdCustomResolutionEntry(width, height, refresh);
            if (!IsDuplicate(result, entry))
                result.Add(entry);
        }
        return result;
    }
}
