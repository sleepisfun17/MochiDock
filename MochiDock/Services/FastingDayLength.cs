namespace MochiDock.Services;

/// <summary>Imsak to Maghrib for a date at the prayer location, from the offline calculator.</summary>
public static class FastingDayLength
{
    /// <summary>Zero when the length cannot be worked out (unknown time zone, or a latitude without a dawn that day).</summary>
    public static TimeSpan Compute(double latitude, double longitude, string zoneId, string method, DateTime date)
    {
        try
        {
            var calculator = new LegacyPrayerCalculator { Zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId) };
            calculator.SetCoordinates(latitude, longitude, "", "");
            var day = calculator.CalculateSchedule(date, string.IsNullOrWhiteSpace(method) ? "MWL" : method);
            var length = day.Maghrib.Time - day.Imsak.Time;
            return length > TimeSpan.Zero ? length : TimeSpan.Zero;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            return TimeSpan.Zero;
        }
    }
}
