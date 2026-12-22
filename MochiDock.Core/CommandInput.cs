using System.Text.RegularExpressions;

namespace MochiDock.Core;

public enum CommandKind { Calculate, Convert, Timer, Task, OpenPage }

/// <summary>One thing Enter can do with the text. <paramref name="Value"/> is the text to copy, the Settings page to open, or the typed text.</summary>
/// <param name="When">A task's day, time and repeat, when the text names them.</param>
public sealed record CommandOption(CommandKind Kind, string Text, string Action, string Value, string When = "");

/// <summary>What the typed text can mean, the most likely first, and a hint for when there is nothing to do yet.</summary>
public sealed record CommandReading(IReadOnlyList<CommandOption> Options, string Hint);

/// <summary>What is turned on, and the loaded currency rates.</summary>
public sealed record CommandContext(DateTime Now, bool Tasks, bool Timers, bool Rates, IReadOnlyDictionary<string, decimal> Pairs);

/// <summary>
/// The command box: one line of text that is a calculation, an amount of money, a timer, a task or the name of a Settings page. It only
/// decides what the text means; the timer, task, converter and Settings search rules are the ones their own pages use.
/// </summary>
public static partial class CommandInput
{
    public const string DefaultHotkey = "Ctrl+Alt+T";
    public const int MaxLength = 200, MaxOptions = 5;
    public const string Examples = "tea 4 min · Dentist tomorrow 10:00 · 5000 yen · 125000 * 11% · charger";
    private const int MaxPages = 2;

    // "Review in 30 min" is a task that is due then; "tea 4 min" and "pasta for 9 min" are timers.
    [GeneratedRegex(@"\S\s+in\s+\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DueIn();
    // "Buy milk 2": more likely a task than a timer of two minutes. "25" alone is a timer.
    [GeneratedRegex(@"\S\s+\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex EndsWithBareNumber();

    public static CommandReading Read(string? text, CommandContext context)
    {
        string input = (text ?? "").Trim();
        if (input.Length == 0) return new([], Examples);

        if (FxConverter.NamesCurrency(input))
        {
            if (!context.Rates) return new([], "Turn on the FX rates tab to convert currencies");
            var (result, problem) = FxConverter.Convert(input, context.Pairs, "USD");
            return result is null ? new([], problem!)
                : new([new(CommandKind.Convert, result, "Copy", result[(result.IndexOf(" = ", StringComparison.Ordinal) + 3)..])], "");
        }

        var options = new List<CommandOption>();
        if (Calculator.Evaluate(input) is var (expression, value))
            options.Add(new(CommandKind.Calculate, $"{expression} = {Calculator.Show(value)}", "Copy", Calculator.Plain(value)));

        bool words = input.Any(char.IsLetter);
        var timer = options.Count == 0 && QuickTimers.Parse(input) is { } t
            ? new CommandOption(CommandKind.Timer, QuickTimers.PresetText(new TimerUse { Name = t.Name, Seconds = (int)t.Length.TotalSeconds }), "Start timer", input) : null;
        string preview = words ? TaskRepeatInput.Preview(input, context.Now, context.Now.Date) : "";
        // The time stands beside the action, where a long title cannot push it out of sight.
        string title = preview.Length > 0 ? TaskRepeatInput.ParseNew(input, context.Now, null, context.Now.Date).Title : input;
        string when = preview.Length > title.Length + 3 ? preview[(title.Length + 3)..] : "";
        var task = words ? new CommandOption(CommandKind.Task, title, when.Length > 0 ? when + " · Add task" : "Add task", input, when) : null;
        bool taskFirst = words && (DueIn().IsMatch(input) || EndsWithBareNumber().IsMatch(input));

        // A page is what a word or two means only when they name one; a day or a time makes it a task.
        if (timer is null && options.Count == 0 && preview.Length == 0)
            options.AddRange(Pages(input).Select(p => new CommandOption(CommandKind.OpenPage, p.Title, "Open settings", p.Id)));
        foreach (var option in taskFirst ? new[] { task, timer } : new[] { timer, task })
            if (option is not null && (option.Kind == CommandKind.Timer ? context.Timers : context.Tasks)) options.Add(option);

        string hint = options.Count > 0 ? ""
            : timer is not null && !context.Timers ? "Turn on the Focus tab to use timers"
            : task is not null ? "Turn on the Today tab to add tasks"
            : "Keep typing, such as " + Examples;
        return new(options.Take(MaxOptions).ToList(), hint);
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
