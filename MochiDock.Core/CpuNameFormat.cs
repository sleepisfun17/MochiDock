using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>Formats raw Windows processor brand strings for compact UI cards while preserving full names elsewhere.</summary>
public static partial class CpuNameFormat
{
    private static readonly Regex TrademarkRegex = new(@"\((?:R|TM|C)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex GenPrefixRegex = new(@"^\d+(?:st|nd|rd|th)\s+Gen\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TrailingSuffixRegex = new(
        @"(?:\s+CPU\s*@.*|\s+@\s*\d.*|\s+\d+-Core\s+Processor.*|\s+Processor\b.*|\s+w/\s*Radeon.*|\s+with\s+Radeon.*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s{2,}", RegexOptions.Compiled);

    public static string Shorten(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "CPU";

        string trimmed = raw.Trim();
        string s = TrademarkRegex.Replace(trimmed, "");
        s = MultiSpaceRegex.Replace(s, " ").Trim();
        s = GenPrefixRegex.Replace(s, "");
        s = TrailingSuffixRegex.Replace(s, "");
        s = MultiSpaceRegex.Replace(s, " ").Trim();

        return s.Length > 0 ? s : trimmed;
    }
}
