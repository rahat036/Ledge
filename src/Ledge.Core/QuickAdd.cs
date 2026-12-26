using System.Globalization;
using System.Text.RegularExpressions;

namespace Ledge.Core;

public sealed record QuickEntry(string Title, DateTime? Start, bool AllDay);

/// <summary>Turns a line such as <c>Dentist tomorrow at 3pm</c> into an event. A line without a date or time is a to-do.</summary>
public static partial class QuickAdd
{
    private const string Months = "jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"\b(?:on\s+)?(\d{4})-(\d{2})-(\d{2})\b", Options)]
    private static partial Regex IsoDate();
    [GeneratedRegex(@"\b(?:on\s+)?(\d{1,2})\.(\d{1,2})\.(\d{4})?(?!\d)", Options)]
    private static partial Regex DottedDate();
    [GeneratedRegex(@"\b(?:on\s+)?(\d{1,2})(?:st|nd|rd|th)?\s+(" + Months + @")\b", Options)]
    private static partial Regex DayMonth();
    [GeneratedRegex(@"\b(?:on\s+)?(" + Months + @")\s+(\d{1,2})(?:st|nd|rd|th)?\b(?!:)", Options)]
    private static partial Regex MonthDay();
    [GeneratedRegex(@"\b(today|tonight|tomorrow)\b", Options)]
    private static partial Regex NearDay();
    [GeneratedRegex(@"\b(?:on\s+|next\s+)?(monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b", Options)]
    private static partial Regex Weekday();
    [GeneratedRegex(@"\b(?:at\s+)?(\d{1,2})(?::([0-5]\d))?\s*(am|pm)\b", Options)]
    private static partial Regex TwelveHour();
    [GeneratedRegex(@"\b(?:at\s+)?([01]?\d|2[0-3]):([0-5]\d)\b", Options)]
    private static partial Regex TwentyFourHour();
    [GeneratedRegex(@"\bat\s+([01]?\d|2[0-3])\b", Options)]
    private static partial Regex AtHour();
    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    public static QuickEntry Parse(string input, DateTime now)
    {
        var text = input.Trim();
        var date = TakeDate(ref text, now);
        var time = TakeTime(ref text);

        var title = Spaces().Replace(text, " ").Trim(' ', ',', '-', '.');
        if (title.Length == 0) title = "Event";
        if (date is null && time is null) return new QuickEntry(input.Trim(), null, false);
        if (time is null) return new QuickEntry(title, date!.Value, true);

        var start = (date ?? now.Date) + time.Value;
        // "Call mum at 9", typed at ten, means tomorrow.
        if (date is null && start < now) start = start.AddDays(1);
        return new QuickEntry(title, start, false);
    }

    private static DateTime? TakeDate(ref string text, DateTime now)
    {
        var today = now.Date;
        if (IsoDate().Match(text) is { Success: true } iso && Make(Int(iso, 1), Int(iso, 2), Int(iso, 3)) is { } a) return Cut(ref text, iso, a);
        if (DottedDate().Match(text) is { Success: true } dotted)
        {
            var found = dotted.Groups[3].Success ? Make(Int(dotted, 3), Int(dotted, 2), Int(dotted, 1)) : Coming(Int(dotted, 2), Int(dotted, 1), today);
            if (found is { } b) return Cut(ref text, dotted, b);
        }
        if (DayMonth().Match(text) is { Success: true } dm && Coming(Month(dm.Groups[2].Value), Int(dm, 1), today) is { } c) return Cut(ref text, dm, c);
        if (MonthDay().Match(text) is { Success: true } md && Coming(Month(md.Groups[1].Value), Int(md, 2), today) is { } d) return Cut(ref text, md, d);
        if (NearDay().Match(text) is { Success: true } near)
            return Cut(ref text, near, near.Value.Equals("tomorrow", StringComparison.OrdinalIgnoreCase) ? today.AddDays(1) : today);
        if (Weekday().Match(text) is { Success: true } weekday)
        {
            var wanted = Enum.Parse<DayOfWeek>(weekday.Groups[1].Value, true);
            var ahead = ((int)wanted - (int)today.DayOfWeek + 7) % 7;
            return Cut(ref text, weekday, today.AddDays(ahead == 0 ? 7 : ahead));
        }
        return null;
    }

    private static TimeSpan? TakeTime(ref string text)
    {
        if (TwelveHour().Match(text) is { Success: true } twelve && Int(twelve, 1) is >= 1 and <= 12 and var hour)
        {
            var pm = twelve.Groups[3].Value.Equals("pm", StringComparison.OrdinalIgnoreCase);
            var minutes = twelve.Groups[2].Success ? Int(twelve, 2) : 0;
            return Cut(ref text, twelve, new TimeSpan(hour % 12 + (pm ? 12 : 0), minutes, 0));
        }
        if (TwentyFourHour().Match(text) is { Success: true } full) return Cut(ref text, full, new TimeSpan(Int(full, 1), Int(full, 2), 0));
        if (AtHour().Match(text) is { Success: true } at) return Cut(ref text, at, new TimeSpan(Int(at, 1), 0, 0));
        return null;
    }

    private static T Cut<T>(ref string text, Match match, T value)
    {
        text = text.Remove(match.Index, match.Length);
        return value;
    }

    private static int Int(Match match, int group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    private static int Month(string name) => Array.IndexOf(["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"], name[..3].ToLowerInvariant()) + 1;

    private static DateTime? Make(int year, int month, int day)
        => year is >= 1900 and <= 9000 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new DateTime(year, month, day) : null;

    private static DateTime? Coming(int month, int day, DateTime today)
        => Make(today.Year, month, day) is { } date && date >= today ? date : Make(today.Year + 1, month, day);
}
