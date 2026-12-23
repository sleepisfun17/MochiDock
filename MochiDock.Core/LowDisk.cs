using System.Globalization;

namespace MochiDock.Core;

public readonly record struct DriveSpace(string Name, long FreeBytes, long TotalBytes);

/// <summary>When a drive counts as nearly full, and what the notice says. Each drive is told at most once a day.</summary>
public static class LowDisk
{
    public const int DefaultLimitGb = 10;
    public static readonly IReadOnlyList<int> LimitsGb = [5, 10, 20, 50, 100];
    private const double Gb = 1024d * 1024 * 1024;

    public static int ValidLimit(int gb) => LimitsGb.Contains(gb) ? gb : DefaultLimitGb;

    /// <summary>Less than the chosen limit is free. On a small drive a tenth of its size counts instead, so it does not always warn.</summary>
    public static bool IsLow(DriveSpace drive, int limitGb) =>
        drive.TotalBytes > 0 && drive.FreeBytes < Math.Min(limitGb * Gb, drive.TotalBytes * 0.1);

    /// <summary>The low drives that were not told today. <paramref name="toldOn"/> maps a drive to the day it was last told (yyyy-MM-dd).</summary>
    public static IReadOnlyList<DriveSpace> Due(IEnumerable<DriveSpace> drives, int limitGb, IReadOnlyDictionary<string, string> toldOn, DateTime today) =>
        drives.Where(d => IsLow(d, limitGb) && !(toldOn.TryGetValue(d.Name, out var day) && day == Day(today))).ToList();

    public static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>"Drive C: is almost full · 8.2 GB free", or "2 drives are almost full · C: 8.2 GB, D: 640 MB free".</summary>
    public static string Text(IReadOnlyList<DriveSpace> drives) => drives.Count == 1
        ? $"Drive {drives[0].Name} is almost full · {Size(drives[0].FreeBytes)} free"
        : $"{drives.Count} drives are almost full · {string.Join(", ", drives.Select(d => $"{d.Name} {Size(d.FreeBytes)}"))} free";

    private static string Size(long bytes) => bytes >= Gb
        ? string.Create(CultureInfo.InvariantCulture, $"{bytes / Gb:0.0} GB")
        : string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024):0} MB");
}
