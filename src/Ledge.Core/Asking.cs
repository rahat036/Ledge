using System.Globalization;
using System.Text.RegularExpressions;

namespace Ledge.Core;

/// <summary>What the model may do. Whatever it says, nothing outside this list can happen, and the user confirms each one.</summary>
public abstract record Wish
{
    public sealed record Todo(string Text) : Wish;
    public sealed record Event(QuickEntry Entry) : Wish;
    public sealed record Timer(TimeSpan Length, string Label) : Wish;
    public sealed record Media(MediaAct Act) : Wish;
    /// <param name="Percent">Exactly this, or null for a step.</param>
    public sealed record Volume(int? Percent, int Step, bool? Muted) : Wish;
    public sealed record Brightness(int? Percent, int Step) : Wish;
    public sealed record Look(bool Dark) : Wish;
    public sealed record Open(string App) : Wish;
    public sealed record Weather(string Town) : Wish;
    public sealed record Web(string Words) : Wish;
    public sealed record Say(string Text) : Wish;
}

public enum MediaAct { Play, Pause, Next, Previous }

/// <summary>Tells the model how to answer, and reads what it answered with some distrust.</summary>
public static partial class Asking
{
    public const string Instructions = """
        You turn what the user says into one command for a desktop app. Reply with exactly one line in one of these forms:

        todo: something to do, without a day or time
        event: title @ day and time in English, as said
        timer: length @ label
        media: play, pause, next or previous
        volume: up, down, mute, unmute or a number
        brightness: up, down or a number
        theme: dark or light
        open: name of the app
        weather: name of the town, or here
        web: search words, for news, prices, results and anything that changes
        answer: a short answer in the user's language, for everything else

        Examples:
        remind me to call Anna tomorrow at 3
        event: Call Anna @ tomorrow at 3
        Erinnere mich morgen um 9 Uhr an den Zahnarzt
        event: Zahnarzt @ tomorrow at 9:00
        team lunch on Thursday 12:30
        event: Team lunch @ Thursday 12:30
        I need to buy milk
        todo: Buy milk
        Fenster putzen
        todo: Fenster putzen
        half an hour for the pizza
        timer: 30 min @ Pizza
        wake me in 2 hours
        timer: 2 h @ Wake up
        stop the music
        media: pause
        Musik weiter
        media: play
        I don't like this song
        media: next
        go back one song
        media: previous
        it is too loud
        volume: down
        I can hardly hear it
        volume: up
        I can't hear anything
        volume: up
        silence
        volume: mute
        volume to 60
        volume: 60
        the screen is too bright
        brightness: down
        mehr Helligkeit
        brightness: up
        brightness 80 percent
        brightness: 80
        use dark mode
        theme: dark
        start word
        open: Word
        I want to edit a photo in Paint
        open: Paint
        do I need an umbrella in Vienna
        weather: Vienna
        how warm is it outside
        weather: here
        latest news about Tesla
        web: latest news Tesla
        who won the race last Sunday
        web: race winner last Sunday
        what is the longest river in Africa
        answer: The Nile.
        was heißt danke auf Spanisch
        answer: Gracias.
        """;

    /// <summary>A first question, asked when the model is loaded, so that it has read the instructions before the user asks.</summary>
    public const string WarmUp = "start outlook";

    [GeneratedRegex(@"^\W*([a-z]+)\s*:\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex Command();
    [GeneratedRegex(@"^\W*command\s*:\s*(?=\S)", RegexOptions.IgnoreCase)]
    private static partial Regex Label();
    [GeneratedRegex(@"^(?:start|open|launch)\s+([^:;]+)", RegexOptions.IgnoreCase)]
    private static partial Regex StartWord();
    [GeneratedRegex(@"^(?:open|launch|starte|öffne)\s+(\S+)$", RegexOptions.IgnoreCase)]
    private static partial Regex OtherStart();
    [GeneratedRegex(@"\d+")]
    private static partial Regex Number();
    [GeneratedRegex(@"\b(today|tonight|tomorrow|morning|noon|afternoon|evening|night|mon|tue|wed|thu|fri|sat|sun|(mon|tues|wednes|thurs|fri|satur|sun)day|week|month|jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec|january|february|march|april|june|july|august|september|october|november|december|heute|morgen|übermorgen|abend|mittag|nacht|montag|dienstag|mittwoch|donnerstag|freitag|samstag|sonntag|woche|monat|januar|jänner|februar|märz|mai|juni|juli|oktober|dezember|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimeWord();
    [GeneratedRegex(@"\bat\s+(\d{1,2})(?::(\d{2}))?(?!\s*[:\d]|\s*[ap]\.?m)", RegexOptions.IgnoreCase)]
    private static partial Regex PlainHour();
    [GeneratedRegex(@"\b(uhr|am|pm|a\.m\.|morning|früh|night|\d{1,2}:\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex SaysWhichHalf();

    /// <param name="said">What the user typed. Times that do not appear in it are inventions.</param>
    public static Wish? Read(string reply, string said, DateTime now)
    {
        // Small models sometimes go on after the first command.
        var line = reply.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        // "command: todo: Buy milk", as they put it now and then, and "start Outlook" without a colon.
        line = Label().Replace(line, "");
        if (StartWord().Match(line) is { Success: true } start) line = "open: " + start.Groups[1].Value;
        var match = Command().Match(line);
        // Without a command it was not sure, and then what it says is rarely right.
        if (!match.Success) return new Wish.Web(said.Trim());
        var word = match.Groups[1].Value.ToLowerInvariant();
        var rest = match.Groups[2].Value.Trim();
        if (word == "answer")
        {
            var answer = reply[(reply.IndexOf(':') + 1)..].Trim();
            return answer.Length > 0 ? new Wish.Say(answer) : null;
        }
        var second = rest.IndexOf(';');
        if (second > 0) rest = rest[..second].Trim();
        rest = rest.Trim('"', ' ');
        var small = rest.TrimEnd('.', '!').ToLowerInvariant();

        return word switch
        {
            "todo" when rest.Length > 0 => Mistaken(rest) ?? new Wish.Todo(Before(rest)),
            "event" when rest.Length > 0 => ReadEvent(rest, said, now),
            "timer" => ReadTimer(rest),
            "media" => small switch
            {
                "play" or "resume" => new Wish.Media(MediaAct.Play),
                "pause" or "stop" => new Wish.Media(MediaAct.Pause),
                "next" or "skip" => new Wish.Media(MediaAct.Next),
                "previous" or "back" => new Wish.Media(MediaAct.Previous),
                _ => null,
            },
            "volume" => small switch
            {
                "up" => new Wish.Volume(null, 15, null),
                "down" => new Wish.Volume(null, -15, null),
                "mute" => new Wish.Volume(null, 0, true),
                "unmute" => new Wish.Volume(null, 0, false),
                _ => Percent(small, said) is { } level ? new Wish.Volume(level, 0, null) : null,
            },
            "brightness" => small switch
            {
                "up" => new Wish.Brightness(null, 20),
                "down" => new Wish.Brightness(null, -20),
                _ => Percent(small, said) is { } level ? new Wish.Brightness(level, 0) : null,
            },
            "theme" => small switch { "dark" => new Wish.Look(true), "light" => new Wish.Look(false), _ => null },
            "open" when rest.Length > 0 => new Wish.Open(rest),
            "weather" => new Wish.Weather(small is "here" or "" ? "" : rest),
            "web" when rest.Length > 0 => new Wish.Web(rest),
            _ => null,
        };
    }

    /// <summary>"Timer 20 min" and "starte Excel" are sometimes taken for things to do.</summary>
    private static Wish? Mistaken(string text)
    {
        if (text.StartsWith("timer ", StringComparison.OrdinalIgnoreCase)) return ReadTimer(text[6..]);
        return OtherStart().Match(text) is { Success: true } start ? new Wish.Open(start.Groups[1].Value) : null;
    }

    private static string Before(string text) => text.IndexOf(" @ ", StringComparison.Ordinal) is > 0 and var at ? text[..at].Trim() : text;

    private static Wish ReadEvent(string rest, string said, DateTime now)
    {
        var at = rest.IndexOf('@');
        var title = (at < 0 ? rest : rest[..at]).Trim(' ', '-', ',');
        var when = at < 0 ? "" : rest[(at + 1)..].Replace("@", " at ").Trim();
        if (title.Length == 0) title = said.Trim();
        when = when.Replace("noon", "12:00", StringComparison.OrdinalIgnoreCase).Replace("after12:00", "afternoon", StringComparison.OrdinalIgnoreCase);
        // A day or time that the user has not mentioned is made up, and a wrong appointment is worse than none.
        if (when.Length == 0 || !(Number().IsMatch(said) || TimeWord().IsMatch(said)) || !NumbersAreFrom(when, said)) return new Wish.Todo(title);
        if (!SaysWhichHalf().IsMatch(said)) when = PlainHour().Replace(when, Afternoon);
        return QuickAdd.Parse(when, now) is { Start: { } start } entry ? new Wish.Event(new QuickEntry(title, start, entry.AllDay)) : new Wish.Todo(title);
    }

    /// <summary>Nobody who says "tomorrow at 3" means the night.</summary>
    private static string Afternoon(Match match)
        => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) is >= 1 and <= 6 and var hour ? $"at {hour + 12}:{(match.Groups[2].Success ? match.Groups[2].Value : "00")}" : match.Value;

    private static bool NumbersAreFrom(string when, string said)
    {
        var known = Number().Matches(said).Select(m => int.TryParse(m.Value, out var n) ? n : -1).ToHashSet();
        // "3 pm" may come back as 15:00, "halb drei" and "noon" with numbers of their own.
        return Number().Matches(when).Select(m => int.TryParse(m.Value, out var n) ? n : -1)
            .All(n => n is 0 or 12 or 30 || known.Contains(n) || known.Contains(n - 12) || known.Contains(n + 12) || known.Count == 0 && TimeWord().IsMatch(said) && n <= 12 && SaysNumberWord(said));
    }

    private static bool SaysNumberWord(string said) => Regex.IsMatch(said, @"\b(one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|eins?|zwei|drei|vier|fünf|sechs|sieben|acht|neun|zehn|elf|zwölf)\b", RegexOptions.IgnoreCase);

    private static Wish? ReadTimer(string rest)
    {
        var at = rest.IndexOf('@');
        var length = (at < 0 ? rest : rest[..at]).Trim();
        var label = at < 0 ? "" : rest[(at + 1)..].Trim();
        if (label.Equals("timer", StringComparison.OrdinalIgnoreCase)) label = "";
        // "How many minutes are in a day" is not a wish for a timer of a day.
        return Durations.TryParse(length, out var time, out _) && time <= TimeSpan.FromHours(12) ? new Wish.Timer(time, label) : null;
    }

    private static int? Percent(string text, string said)
        => Number().Match(text) is { Success: true } found && int.TryParse(found.Value, out var value) && value is >= 0 and <= 100 && said.Contains(found.Value, StringComparison.Ordinal) ? value : null;

    /// <summary>What a model says to itself before it answers is not part of the answer.</summary>
    public static string WithoutThoughts(string text)
    {
        const string start = "<think>", end = "</think>";
        text = text.TrimStart();
        if (!text.StartsWith(start, StringComparison.Ordinal)) return start.StartsWith(text, StringComparison.Ordinal) ? "" : text;
        var at = text.IndexOf(end, StringComparison.Ordinal);
        return at < 0 ? "" : text[(at + end.Length)..].TrimStart();
    }

    /// <summary>
    /// Numbers in a translation that the original does not have, or has less often. Amounts and dates are what a
    /// model must not get wrong, so the user is told to look.
    /// </summary>
    public static List<string> NewNumbers(string original, string result)
    {
        static string Bare(Match m) => new string([.. m.Value.Where(char.IsDigit)]).TrimStart('0');
        var left = Grouped().Matches(original).Select(Bare).CountBy(n => n).ToDictionary(n => n.Key, n => n.Value);
        var strange = new List<string>();
        foreach (Match match in Grouped().Matches(result))
        {
            var number = Bare(match);
            if (number.Length == 0) continue;
            if (left.GetValueOrDefault(number) > 0) left[number]--;
            else strange.Add(match.Value);
        }
        return [.. strange.Distinct()];
    }

    [GeneratedRegex(@"\d+(?:[.,’' ]\d{3})*(?!\d)")]
    private static partial Regex Grouped();
}
