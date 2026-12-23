using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>"awake 2h" and "music off in 30 min": two switches that turn themselves off or act at a set time.</summary>
public static partial class SleepTimers
{
    public static readonly TimeSpan DefaultAwake = TimeSpan.FromHours(2), DefaultMusic = TimeSpan.FromMinutes(30);
    /// <summary>The lengths in the tiles' right-click menus, in minutes.</summary>
    public static readonly IReadOnlyList<int> AwakeChoices = [30, 60, 120, 240, 480], MusicChoices = [15, 30, 45, 60, 90];
    /// <summary>The PC slept past the time: whatever plays now was started later, so it is left alone.</summary>
    public static readonly TimeSpan PauseWithin = TimeSpan.FromMinutes(1);

    [GeneratedRegex(@"^(?:(?:keep|stay)\s+)?awake(?:\s+(?:for\s+)?(?<rest>\S.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Awake();
    [GeneratedRegex(@"^(?:music\s+off|sleep\s+timer|(?<verb>stop|pause)\s+(?:the\s+)?music)(?:\s+(?:(?:in|after|for)\s+)?(?<rest>\S.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Music();

    /// <summary>What the text asks for, or null when it is something else. The option's value is the length in seconds, 0 to stop.</summary>
    public static CommandOption? Read(string input, DateTime now, DateTime? awakeUntil, DateTime? musicOffAt)
    {
        if (Awake().Match(input) is { Success: true } awake)
        {
            bool on = awakeUntil > now;
            string rest = awake.Groups["rest"].Value;
            if (IsStop(rest) || rest.Length == 0 && on)
                return on ? new(CommandKind.KeepAwake, "Let the PC sleep again", "Awake until " + Clock(awakeUntil!.Value, now), "0") : null;
            return Length(rest, DefaultAwake) is { } length
                ? new(CommandKind.KeepAwake, "Keep the PC awake until " + Clock(now + length, now), "Keep awake", Seconds(length)) : null;
        }
        if (Music().Match(input) is { Success: true } music)
        {
            bool on = musicOffAt > now;
            string rest = music.Groups["rest"].Value;
            if (IsStop(rest) || rest.Length == 0 && on)
                return on ? new(CommandKind.MusicOff, "Keep the music playing", "Set to pause at " + Clock(musicOffAt!.Value, now), "0") : null;
            // "pause music" means now, not in half an hour.
            if (rest.Length == 0 && music.Groups["verb"].Success) return null;
            return Length(rest, DefaultMusic) is { } length
                ? new(CommandKind.MusicOff, "Pause the music at " + Clock(now + length, now), "Set", Seconds(length)) : null;
        }
        return null;
    }

    private static bool IsStop(string rest) => rest.ToLowerInvariant() is "off" or "stop" or "end" or "cancel";

    // Only a length: "awake baby 10 min" is something else.
    private static TimeSpan? Length(string rest, TimeSpan none) =>
        rest.Length == 0 ? none : char.IsAsciiDigit(rest[0]) && QuickTimers.Parse("x " + rest) is { Name: "X" } typed ? typed.Length : null;

    private static string Seconds(TimeSpan length) => ((int)length.TotalSeconds).ToString(CultureInfo.InvariantCulture);

    public static string Clock(DateTime time, DateTime now) => time.ToString(time.Date == now.Date ? "HH:mm" : "ddd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"1 h 59 min left"; the last minute counts as one. From ten hours on only the hours, to fit the tile.</summary>
    public static string LeftText(TimeSpan left) => (left.TotalHours > 10 ? $"{(int)Math.Ceiling(left.TotalHours)} h" : LengthText((int)Math.Ceiling(left.TotalMinutes))) + " left";

    public static string LengthText(int minutes) => minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
}
