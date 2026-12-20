using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>One decoded usage entry from Chromium's Simple Cache.</summary>
public sealed record SimpleCacheUsageEntry(string OrganizationId, string JsonBody, DateTimeOffset? ResponseDate);

/// <summary>
/// Pure, bounded parser for Chromium Simple Cache <c>_0</c> stream entries holding Claude Desktop's
/// <c>GET /api/organizations/&lt;uuid&gt;/usage</c> response. Reads only the 24-byte header and key first so
/// unrelated cache entries are skipped cheaply.
/// </summary>
public static partial class ChromiumSimpleCache
{
    public const int HeaderBytes = 24;
    public const ulong EntryMagic = 0xfcfb_6d1b_a772_5c30UL;
    public const int MaxEntryBytes = 512 * 1024;
    public const int MaxKeyBytes = 8 * 1024;
    public const int MaxDecompressedBytes = 256 * 1024;

    private static readonly byte[] GzipMagic = { 0x1f, 0x8b };
    private static readonly byte[] ZstdMagic = { 0x28, 0xb5, 0x2f, 0xfd };

    /// <summary>
    /// Parses the 24-byte Simple Cache header (<c>SimpleFileHeader</c>) and returns the key length, or null
    /// if the bytes are not a valid Simple Cache entry.
    /// </summary>
    public static int? ReadKeyLength(ReadOnlySpan<byte> header)
    {
        if (header.Length < HeaderBytes) return null;
        ulong magic = BinaryPrimitives.ReadUInt64LittleEndian(header[..8]);
        if (magic != EntryMagic) return null;
        uint keyLength = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(12, 4));
        if (keyLength == 0 || keyLength > MaxKeyBytes) return null;
        return (int)keyLength;
    }

    /// <summary>
    /// Extracts the organization UUID when <paramref name="key"/> is a Claude Desktop usage endpoint URL
    /// (for example <c>...https://claude.ai/api/organizations/&lt;uuid&gt;/usage?skip_spend=1</c>).
    /// </summary>
    public static string? ExtractUsageOrganization(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        var match = UsageUrlRegex().Match(key);
        return match.Success ? match.Groups["org"].Value.ToLowerInvariant() : null;
    }

    /// <summary>
    /// Parses a complete <c>_0</c> Simple Cache entry buffer, returning the organization ID, JSON body, and
    /// optional HTTP <c>Date:</c> header timestamp. Pass <paramref name="zstdDecompress"/> to decode zstd bodies.
    /// </summary>
    public static SimpleCacheUsageEntry? ParseEntry(ReadOnlySpan<byte> entryBytes, Func<byte[], byte[]?>? zstdDecompress = null)
    {
        if (entryBytes.Length <= HeaderBytes || entryBytes.Length > MaxEntryBytes) return null;
        int? keyLength = ReadKeyLength(entryBytes);
        if (keyLength is not { } keyLen || HeaderBytes + keyLen >= entryBytes.Length) return null;

        string key = Encoding.UTF8.GetString(entryBytes.Slice(HeaderBytes, keyLen));
        string? orgId = ExtractUsageOrganization(key);
        if (orgId is null) return null;

        // The HTTP body starts immediately after the key (stream 0); trailer/headers follow.
        ReadOnlySpan<byte> afterKey = entryBytes[(HeaderBytes + keyLen)..];
        string? body = TryDecodeJsonBody(afterKey, zstdDecompress);
        if (body is null) return null;

        DateTimeOffset? responseDate = TryExtractHttpDate(afterKey);
        return new SimpleCacheUsageEntry(orgId, body, responseDate);
    }

    private static string? TryDecodeJsonBody(ReadOnlySpan<byte> data, Func<byte[], byte[]?>? zstdDecompress)
    {
        if (data.Length == 0) return null;

        // 1. Plain JSON directly at stream 0 start.
        if (data[0] == (byte)'{')
        {
            return TrySliceJsonObject(data);
        }

        // 2. Gzip stream.
        if (data.Length >= 2 && data[0] == GzipMagic[0] && data[1] == GzipMagic[1])
        {
            byte[]? inflated = DecompressGzip(data);
            return inflated is null ? null : TrySliceJsonObject(inflated);
        }

        // 3. Zstd stream.
        if (data.Length >= 4 && data.Slice(0, 4).SequenceEqual(ZstdMagic) && zstdDecompress is not null)
        {
            byte[]? inflated = zstdDecompress(data.ToArray());
            return inflated is null || inflated.Length > MaxDecompressedBytes ? null : TrySliceJsonObject(inflated);
        }

        // 4. Brotli stream fallback (Chromium often stores stream 0 body raw without a magic header).
        byte[]? brotli = DecompressBrotli(data);
        if (brotli is not null)
        {
            string? json = TrySliceJsonObject(brotli);
            if (json is not null) return json;
        }

        return null;
    }

    private static string? TrySliceJsonObject(ReadOnlySpan<byte> bytes)
    {
        int start = bytes.IndexOf((byte)'{');
        if (start < 0) return null;
        int end = bytes.LastIndexOf((byte)'}');
        if (end <= start) return null;
        string text = Encoding.UTF8.GetString(bytes.Slice(start, end - start + 1));
        return text.Contains("\"five_hour\"", StringComparison.Ordinal) ||
               text.Contains("\"seven_day\"", StringComparison.Ordinal)
            ? text
            : null;
    }

    private static byte[]? DecompressGzip(ReadOnlySpan<byte> data)
    {
        try
        {
            using var input = new MemoryStream(data.ToArray());
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            return ReadBounded(gzip);
        }
        catch (Exception) { return null; }
    }

    private static byte[]? DecompressBrotli(ReadOnlySpan<byte> data)
    {
        try
        {
            using var input = new MemoryStream(data.ToArray());
            using var brotli = new BrotliStream(input, CompressionMode.Decompress);
            return ReadBounded(brotli);
        }
        catch (Exception) { return null; }
    }

    private static byte[]? ReadBounded(Stream stream)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[4096];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (output.Length + read > MaxDecompressedBytes) return null;
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    /// <summary>Finds an HTTP <c>date:</c> header line inside the raw entry metadata (latin-1 safe scan).</summary>
    public static DateTimeOffset? TryExtractHttpDate(ReadOnlySpan<byte> data)
    {
        string ascii = Encoding.Latin1.GetString(data);
        var match = HttpDateRegex().Match(ascii);
        if (!match.Success) return null;
        return DateTimeOffset.TryParse(match.Groups["date"].Value.Trim(), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : null;
    }

    [GeneratedRegex(@"/api/organizations/(?<org>[0-9a-fA-F-]{8,64})/usage(?:\?|$|\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UsageUrlRegex();

    [GeneratedRegex(@"(?i)\bdate:\s*(?<date>[A-Za-z]{3},\s+\d{1,2}\s+[A-Za-z]{3}\s+\d{4}\s+\d{2}:\d{2}:\d{2}\s+GMT)")]
    private static partial Regex HttpDateRegex();
}
