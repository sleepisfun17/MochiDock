using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

public enum CommandKind { Calculate, Convert, Answer, Timer, Task, OpenPage, OpenTab, StartGame, Microphone, Snooze, KeepAwake, MusicOff, CopyPinned, Scene }

/// <summary>One thing Enter can do with the text. <paramref name="Value"/> is the text to copy, the Settings page to open, or the typed text.</summary>
/// <param name="When">A task's day, time and repeat, when the text names them.</param>
public sealed record CommandOption(CommandKind Kind, string Text, string Action, string Value, string When = "");

/// <summary>What the typed text can mean, the most likely first, and a hint for when there is nothing to do yet.</summary>
public sealed record CommandReading(IReadOnlyList<CommandOption> Options, string Hint);

/// <summary>What is turned on, and the loaded currency rates.</summary>
public sealed record CommandContext(DateTime Now, bool Tasks, bool Timers, bool Rates, IReadOnlyDictionary<string, decimal> Pairs)
{
    /// <summary>The dock's tabs that are on, and the games on the Games tab: what to open, and its name.</summary>
    public IReadOnlyList<(string Id, string Name)> Tabs { get; init; } = [];
    public IReadOnlyList<(string Id, string Name)> Games { get; init; } = [];
    /// <summary>The pinned clipboard items that have a name.</summary>
    public IReadOnlyList<(string Id, string Name)> Pinned { get; init; } = [];
    /// <summary>The desk scenes that are turned on.</summary>
    public IReadOnlyList<(string Id, string Name)> Scenes { get; init; } = [];
    /// <summary>Null while it is not known.</summary>
    public bool? MicrophoneMuted { get; init; }
    /// <summary>When the notifications' snooze ends, while there is one.</summary>
    public DateTime? SnoozedUntil { get; init; }
    /// <summary>Until when the PC is kept awake, and when the music pauses, while that is set.</summary>
    public DateTime? AwakeUntil { get; init; }
    public DateTime? MusicOffAt { get; init; }
}

/// <summary>
/// The command box: one line of text that is a calculation, an amount of money or of some unit, a question about a day or a city's time,
/// a timer, a task, a desk scene, an action (microphone, snooze, keep awake, music off, a game) or the name of a pinned text, a tab or a Settings page. It only decides what the text means;
/// the timer, task, converter and Settings search rules are the ones their own pages use.
/// </summary>
public static partial class CommandInput
{
    public const string DefaultHotkey = "Ctrl+Alt+T";
    public const int MaxLength = 200, MaxOptions = 5;
    public const string Examples = "tea 4 min · Dentist tomorrow 10:00 · 5000 yen · 125000 * 11% · 5 miles in km · mute mic";
    private const int MaxPages = 2;

    // "Review in 30 min" is a task that is due then; "tea 4 min" and "pasta for 9 min" are timers.
    [GeneratedRegex(@"\S\s+in\s+\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DueIn();
    // "Buy milk 2": more likely a task than a timer of two minutes. "25" alone is a timer.
    [GeneratedRegex(@"\S\s+\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex EndsWithBareNumber();
    [GeneratedRegex(@"^(?:(?<un>un)?mute(?:\s+(?:the\s+)?(?:mic|microphone))?|mic|microphone)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Microphone();
    [GeneratedRegex(@"^(?:snooze(?:\s+notifications?)?(?:\s+(?:for\s+)?(?<rest>\S.*))?|(?<end>unsnooze|resume(?:\s+notifications?)?))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Snooze();

    [GeneratedRegex(@"^scenes?(?:\s+(?<name>\S.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SceneWord();

    public static CommandReading Read(string? text, CommandContext context)
    {
        string input = (text ?? "").Trim();
        if (input.Length == 0) return new([], Examples);

        // A name the user gave to a pinned text wins over what else it could mean.
        if (context.Pinned.Where(p => p.Name.Equals(input, StringComparison.OrdinalIgnoreCase)).Take(1).ToList() is [var named])
            return new([PinnedOption(named)], "");

        // "scene coding", or a scene's whole name. Text after "scene" that fits none is read like any other text.
        if (SceneWord().Match(input) is { Success: true } scene && Scenes(scene.Groups["name"].Value, context.Scenes) is { Count: > 0 } scenes)
        {
            string typed = scene.Groups["name"].Value;
            var found = scenes.Select(SceneOption).ToList();
            // "scene partner lines" can still be a task, unless it names a scene in full.
            if (typed.Length > 0 && context.Tasks && !scenes[0].Name.Equals(typed, StringComparison.OrdinalIgnoreCase))
                found = [.. found.Take(MaxOptions - 1), TaskOption(input, context.Now)];
            return new(found.Take(MaxOptions).ToList(), "");
        }
        if (context.Scenes.Where(s => s.Name.Equals(input, StringComparison.OrdinalIgnoreCase)).Take(1).ToList() is [var whole])
        {
            // A tab, game or page can have the same name: "gaming" is also a Settings page.
            CommandOption[] same = [SceneOption(whole),
                .. Named(input, context.Games, "play ").Select(GameOption), .. Named(input, context.Tabs, "open ").Select(TabOption), .. Pages(input).Select(PageOption)];
            return new(same.Take(MaxOptions).ToList(), "");
        }

        // Before money: "5 pounds in kg" names two weights.
        var unit = UnitConverter.Convert(input);
        if (unit is { Asked: true } asked) return new([new(CommandKind.Convert, asked.Text, "Copy", asked.Copy)], "");
        if (FxConverter.NamesCurrency(input))
        {
            if (!context.Rates) return new([], "Turn on the FX rates tab to convert currencies");
            var (result, problem) = FxConverter.Convert(input, context.Pairs, "USD");
            return result is null ? new([], problem!)
                : new([new(CommandKind.Convert, result, "Copy", result[(result.IndexOf(" = ", StringComparison.Ordinal) + 3)..])], "");
        }

        if (Microphone().Match(input) is { Success: true } mic)
        {
            bool? muted = context.MicrophoneMuted;
            bool toggle = !input.Contains("mute", StringComparison.OrdinalIgnoreCase);
            if (!toggle && muted == !mic.Groups["un"].Success) return new([], muted == true ? "The microphone is already muted" : "The microphone is already on");
            return new([new(CommandKind.Microphone, muted == true ? "Unmute the microphone" : "Mute the microphone", muted == true ? "Unmute" : "Mute", "")], "");
        }

        var options = new List<CommandOption>();
        if (Snooze().Match(input) is { Success: true } snooze && SnoozeOption(snooze, context) is { } quiet) options.Add(quiet);
        if (SleepTimers.Read(input, context.Now, context.AwakeUntil, context.MusicOffAt) is { } sleep) options.Add(sleep);
        if (DateQuestions.Answer(input, context.Now) is var (answer, day)) options.Add(new(CommandKind.Answer, answer, "Copy", day));
        if (Calculator.Evaluate(input) is var (expression, value))
            options.Add(new(CommandKind.Calculate, $"{expression} = {Calculator.Show(value)}", "Copy", Calculator.Plain(value)));

        bool words = input.Any(char.IsLetter);
        var timer = options.Count == 0 && QuickTimers.Parse(input) is { } t
            ? new CommandOption(CommandKind.Timer, QuickTimers.PresetText(new TimerUse { Name = t.Name, Seconds = (int)t.Length.TotalSeconds }), "Start timer", input) : null;
        // "10 m" is ten minutes, but "10 km" is a distance.
        if (unit is { } bare && timer is null) options.Add(new(CommandKind.Convert, bare.Text, "Copy", bare.Copy));
        var task = words ? TaskOption(input, context.Now) : null;
        bool dated = task?.When.Length > 0;
        bool taskFirst = words && (DueIn().IsMatch(input) || EndsWithBareNumber().IsMatch(input));

        if (!dated && timer is null)
        {
            options.AddRange(Named(input, context.Pinned, "copy ").Select(PinnedOption));
            options.AddRange(Named(input, context.Scenes, "scene ").Select(SceneOption));
            options.AddRange(Named(input, context.Games, "play ").Select(GameOption));
            options.AddRange(Named(input, context.Tabs, "open ").Select(TabOption));
        }

        // A page is what a word or two means only when they name one; a day or a time makes it a task.
        if (timer is null && !dated && options.All(o => o.Kind is CommandKind.CopyPinned or CommandKind.Scene or CommandKind.StartGame or CommandKind.OpenTab))
            options.AddRange(Pages(input).Select(PageOption));
        foreach (var option in taskFirst ? new[] { task, timer } : new[] { timer, task })
            if (option is not null && (option.Kind == CommandKind.Timer ? context.Timers : context.Tasks)) options.Add(option);

        string hint = options.Count > 0 ? ""
            : timer is not null && !context.Timers ? "Turn on the Focus tab to use timers"
            : task is not null ? "Turn on the Today tab to add tasks"
            : "Keep typing, such as " + Examples;
        return new(options.Take(MaxOptions).ToList(), hint);
    }

    private static CommandOption GameOption((string Id, string Name) game) => new(CommandKind.StartGame, game.Name, "Start game", game.Id);
    private static CommandOption TabOption((string Id, string Name) tab) => new(CommandKind.OpenTab, tab.Name, "Open tab", tab.Id);
    private static CommandOption PageOption(SettingsSection page) => new(CommandKind.OpenPage, page.Title, "Open settings", page.Id);
    private static CommandOption SceneOption((string Id, string Name) scene) => new(CommandKind.Scene, scene.Name, "Switch scene", scene.Id);

    // All of them after "scene" alone. Otherwise the ones whose name starts with the text, then the ones with words that do; the whole name first.
    private static List<(string Id, string Name)> Scenes(string typed, IReadOnlyList<(string Id, string Name)> all)
    {
        if (typed.Length == 0) return all.ToList();
        string[] words = Words(typed);
        return all.Where(s => s.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
                || words.Length > 0 && words.All(w => Words(s.Name).Any(n => n.StartsWith(w, StringComparison.OrdinalIgnoreCase))))
            .OrderBy(s => s.Name.Equals(typed, StringComparison.OrdinalIgnoreCase) ? 0 : s.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 1 : 2).ToList();
    }

    private static CommandOption PinnedOption((string Id, string Name) pinned) => new(CommandKind.CopyPinned, pinned.Name, "Copy pinned text", pinned.Id);

    /// <summary>The text as a task. Its day and time stand beside the action, where a long title cannot push them out of sight.</summary>
    internal static CommandOption TaskOption(string input, DateTime now)
    {
        string preview = TaskRepeatInput.Preview(input, now, now.Date);
        string title = preview.Length > 0 ? TaskSteps.Split(TaskRepeatInput.ParseNew(input, now, null, now.Date).Title).Title : input;
        string when = preview.Length > title.Length + 3 ? preview[(title.Length + 3)..] : "";
        return new(CommandKind.Task, title, when.Length > 0 ? when + " · Add task" : "Add task", input, when);
    }

    private static CommandOption? SnoozeOption(Match match, CommandContext context)
    {
        bool snoozed = context.SnoozedUntil > context.Now;
        string rest = match.Groups["rest"].Value;
        if (match.Groups["end"].Success || rest.ToLowerInvariant() is "off" or "stop" or "end")
            return snoozed ? new(CommandKind.Snooze, "Resume notifications", "Snoozed until " + context.SnoozedUntil!.Value.ToString("HH:mm", CultureInfo.InvariantCulture), "0") : null;
        TimeSpan length = TimeSpan.FromHours(1);
        if (rest.Length > 0)
        {
            // Only a length: "snooze alarm 10 min" is something else.
            if (!char.IsAsciiDigit(rest[0]) || QuickTimers.Parse("x " + rest) is not { Name: "X" } typed) return null;
            length = typed.Length;
        }
        var until = context.Now + length;
        return new(CommandKind.Snooze, "Snooze notifications until " + until.ToString(until.Date == context.Now.Date ? "HH:mm" : "ddd HH:mm", CultureInfo.InvariantCulture),
            "Snooze", ((int)length.TotalSeconds).ToString(CultureInfo.InvariantCulture));
    }

    // Every typed word starts a word of the name; "play" or "open" may stand before it.
    private static IEnumerable<(string Id, string Name)> Named(string input, IReadOnlyList<(string Id, string Name)> all, string verb)
    {
        if (input.StartsWith(verb, StringComparison.OrdinalIgnoreCase)) input = input[verb.Length..];
        string[] typed = Words(input);
        if (typed.Length == 0 || typed.Sum(w => w.Length) < 3) return [];
        return all.Where(x => typed.All(w => Words(x.Name).Any(n => n.StartsWith(w, StringComparison.OrdinalIgnoreCase)))).Take(MaxPages);
    }

    // Every typed word starts a word of the page's title or search words. A match in the title comes first.
    private static IEnumerable<SettingsSection> Pages(string input)
    {
        string[] typed = Words(input);
        if (typed.Length == 0 || typed.Any(w => w.Length < 2) || typed.Sum(w => w.Length) < 3) return [];
        bool In(string text) { string[] words = Words(text); return typed.All(w => words.Any(x => x.StartsWith(w, StringComparison.OrdinalIgnoreCase))); }
        return SettingsSections.All.Where(s => s.Id != SettingsSections.Home && In(s.Title + " " + s.Keywords)).OrderBy(s => In(s.Title) ? 0 : 1).Take(MaxPages);
    }

    private static string[] Words(string text) => text.Split([' ', '&', ',', '\t'], StringSplitOptions.RemoveEmptyEntries);
}
