using System.Text.Json;
using System.Text.Json.Nodes;

namespace MochiDock.Core;

/// <summary>A text that was sent on purpose through the shared folder. <paramref name="ToPhone"/>: for a phone, so other PCs leave it alone.</summary>
public sealed record LinkedClip(string From, string Id, DateTimeOffset At, string Text, bool ToPhone);

/// <summary>
/// The files that carry a text between a phone and the linked PCs. Each device has one file, which holds only the last text, and nobody
/// takes one that is older than <see cref="Lifetime"/>.
/// </summary>
public static class ClipboardLink
{
    public const string Format = "MochiDock-clip/1", Pattern = "MochiDock-clip-*.json";
    public const int MaxLength = 100_000, MaxFileBytes = 1024 * 1024;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public static string FileName(string device) => $"MochiDock-clip-{device}.json";

    public static string ToText(LinkedClip clip) => new JsonObject
    {
        [nameof(Format)] = Format, ["From"] = clip.From, ["Id"] = clip.Id, ["At"] = clip.At.ToUnixTimeMilliseconds(), ["Text"] = clip.Text, ["To"] = clip.ToPhone ? "phone" : "pc",
    }.ToJsonString();

    /// <summary>Null for a file that is not whole yet or is something else.</summary>
    public static LinkedClip? Parse(string text)
    {
        try
        {
            return JsonNode.Parse(text) is JsonObject o && o[nameof(Format)]?.GetValue<string>() == Format && o["Id"]?.GetValue<string>() is { Length: > 0 } id
                && o["Text"]?.GetValue<string>() is { Length: > 0 and <= MaxLength } clip && o["From"]?.GetValue<string>() is { } from && o["At"] is { } at
                ? new(from, id, DateTimeOffset.FromUnixTimeMilliseconds(at.GetValue<long>()), clip, o["To"]?.GetValue<string>() == "phone") : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or ArgumentException) { return null; }
    }

    /// <summary>The newest text meant for a PC, or null. The clocks of two devices may differ a little, so one from just ahead counts too.</summary>
    public static LinkedClip? Newest(IEnumerable<LinkedClip> clips, DateTimeOffset now) =>
        clips.Where(c => !c.ToPhone && (now - c.At).Duration() < Lifetime).MaxBy(c => c.At);
}
