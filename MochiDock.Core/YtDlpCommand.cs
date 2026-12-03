using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>Pure helpers for running yt-dlp safely: argument construction and download verification.</summary>
public static class YtDlpCommand
{
    public static bool TryParseUrl(string? input, out string url)
    {
        url = string.Empty;
        var trimmed = input?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return false;
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        if (string.IsNullOrEmpty(uri.Host)) return false;
        url = uri.AbsoluteUri;
        return true;
    }

    /// <summary>Builds the argument list (one entry per argument, never a joined string). The URL follows "--" so it cannot be read as an option.</summary>
    /// <summary>MP3 extraction needs ffmpeg; video falls back to a single pre-merged file without it.</summary>
    public static bool RequiresFfmpeg(bool audioOnly) => audioOnly;

    public const string OutputPathPrefix = "MOCHIDOCK_FINAL_PATH:";

    public static IReadOnlyList<string> BuildArguments(string url, string outputDirectory, bool audioOnly, string? ffmpegLocation = null, string? printToFilePath = null)
    {
        var args = new List<string> { "--no-playlist", "--no-simulate", "--no-quiet", "--progress", "--newline" };
        if (!string.IsNullOrWhiteSpace(ffmpegLocation))
        {
            args.Add("--ffmpeg-location");
            args.Add(ffmpegLocation);
        }
        if (audioOnly)
        {
            args.Add("-x");
            args.Add("--audio-format");
            args.Add("mp3");
        }
        else
        {
            args.Add("-f");
            // Merging separate video and audio streams needs ffmpeg; without it take a single-file format.
            args.Add(string.IsNullOrWhiteSpace(ffmpegLocation)
                ? "best[ext=mp4]/best"
                : "bestvideo[ext=mp4]+bestaudio[ext=m4a]/best[ext=mp4]/best");
        }
        if (!string.IsNullOrWhiteSpace(printToFilePath))
        {
            args.Add("--print-to-file");
            args.Add("after_move:%(filepath)s");
            args.Add(printToFilePath);
        }
        else
        {
            args.Add("--print");
            args.Add($"after_move:{OutputPathPrefix}%(filepath)s");
        }
        args.Add("-o");
        args.Add(Path.Combine(outputDirectory, "%(title)s.%(ext)s"));
        args.Add("--");
        args.Add(url);
        return args;
    }

    private static readonly Regex ProgressPercentRegex = new(@"\[download\]\s+([\d\.]+)%", RegexOptions.Compiled);
    private static readonly Regex ProgressSpeedRegex = new(@"\bat\s+(\S+)", RegexOptions.Compiled);
    private static readonly Regex ProgressEtaRegex = new(@"\bETA\s+(\S+)", RegexOptions.Compiled);

    public static bool TryParseProgress(string? line, out double percent, out string detail)
    {
        percent = 0;
        detail = string.Empty;
        if (string.IsNullOrWhiteSpace(line)) return false;

        var match = ProgressPercentRegex.Match(line);
        if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
            return false;

        percent = Math.Clamp(pct, 0, 100);
        var parts = new List<string> { $"{percent:F0}%" };
        var speed = ProgressSpeedRegex.Match(line);
        if (speed.Success && !string.Equals(speed.Groups[1].Value, "Unknown", StringComparison.OrdinalIgnoreCase))
            parts.Add(speed.Groups[1].Value);
        var eta = ProgressEtaRegex.Match(line);
        if (eta.Success && !string.Equals(eta.Groups[1].Value, "Unknown", StringComparison.OrdinalIgnoreCase))
            parts.Add("ETA " + eta.Groups[1].Value);

        detail = string.Join(" · ", parts);
        return true;
    }

    public static bool TryParseStage(string? line, out string stageTitle, out string capsuleText)
    {
        stageTitle = string.Empty;
        capsuleText = string.Empty;
        if (string.IsNullOrWhiteSpace(line)) return false;

        if (line.Contains("[ExtractAudio]", StringComparison.OrdinalIgnoreCase))
        {
            stageTitle = "Converting to MP3…";
            capsuleText = "Converting MP3…";
            return true;
        }
        if (line.Contains("[Merger]", StringComparison.OrdinalIgnoreCase))
        {
            stageTitle = "Merging video & audio…";
            capsuleText = "Merging video…";
            return true;
        }
        if (line.Contains("[Fixup", StringComparison.OrdinalIgnoreCase))
        {
            stageTitle = "Finalizing file…";
            capsuleText = "Finalizing…";
            return true;
        }
        return false;
    }

    public static bool TryParseOutputPath(string? line, out string path)
    {
        path = string.Empty;
        if (string.IsNullOrWhiteSpace(line)) return false;
        string trimmed = line.Trim();
        if (!trimmed.StartsWith(OutputPathPrefix, StringComparison.Ordinal)) return false;
        string candidate = trimmed[OutputPathPrefix.Length..].Trim();
        if (string.IsNullOrWhiteSpace(candidate)) return false;
        path = candidate;
        return true;
    }

    public static bool ValidateOutputInDirectory(string? candidatePath, string expectedDirectory)
    {
        if (string.IsNullOrWhiteSpace(candidatePath) || string.IsNullOrWhiteSpace(expectedDirectory)) return false;
        try
        {
            string dir = Path.GetFullPath(expectedDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(candidatePath);
            return full.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    public static string ResolveDownloadDirectory(string? configuredDirectory, string localAppData)
    {
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            string trimmed = configuredDirectory.Trim();
            try
            {
                if (Path.IsPathRooted(trimmed))
                    return Path.GetFullPath(trimmed);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Fall back to default PairedDrop directory.
            }
        }

        return Path.Combine(localAppData, "MochiDock", "PairedDrop");
    }

    /// <summary>Finds the hex SHA-256 for <paramref name="fileName"/> in a "hash  filename" checksum list.</summary>
    public static string? FindExpectedHash(string checksums, string fileName)
    {
        foreach (var rawLine in checksums.Split('\n'))
        {
            var parts = rawLine.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) continue;
            var name = parts[1].TrimStart('*');
            if (string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase) && parts[0].Length == 64)
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    public static bool HashMatches(byte[] data, string? expectedHex)
    {
        if (string.IsNullOrWhiteSpace(expectedHex)) return false;
        var actual = Convert.ToHexString(SHA256.HashData(data));
        return string.Equals(actual, expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
