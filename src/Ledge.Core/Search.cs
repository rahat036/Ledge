using System.Diagnostics.CodeAnalysis;

namespace Ledge.Core;

/// <summary>How well a name fits what was typed. Zero means not at all.</summary>
public static class Fuzzy
{
    public static int Score(string name, string query)
    {
        query = query.Trim();
        if (query.Length == 0 || name.Length == 0) return 0;
        if (name.Equals(query, StringComparison.OrdinalIgnoreCase)) return 1000;
        // Of two names that fit equally well, the shorter one is the likelier.
        var shorter = Math.Max(0, 50 - name.Length);
        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 800 + shorter;

        var words = name.Split([' ', '-', '_', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(w => w.StartsWith(query, StringComparison.OrdinalIgnoreCase))) return 600 + shorter;
        if (query.Contains(' ') && query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(q => words.Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase)))) return 550 + shorter;
        var initials = string.Concat(words.Select(w => w[0]));
        if (query.Length > 1 && initials.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 500 + shorter;
        if (name.Contains(query, StringComparison.OrdinalIgnoreCase)) return 400 + shorter;
        return query.Length > 2 && IsSubsequence(name, query) ? 100 + shorter : 0;
    }

    private static bool IsSubsequence(string name, string query)
    {
        var at = 0;
        foreach (var c in name)
            if (at < query.Length && char.ToLowerInvariant(c) == char.ToLowerInvariant(query[at])) at++;
        return at == query.Length;
    }
}

/// <summary>What a line typed into search asks for, besides apps and files.</summary>
public abstract record Intent
{
    public sealed record Answer(string Text, string Kind) : Intent;
    public sealed record StartTimer(TimeSpan Length, string Label) : Intent;
    public sealed record AddTodo(string Text) : Intent;
    public sealed record AddEvent(QuickEntry Entry) : Intent;
    public sealed record ShowWeather(string Place) : Intent;
    public sealed record OpenUrl(string Title, Uri Url) : Intent;
}

public static class Intents
{
    public static readonly IReadOnlyDictionary<string, string> Engines = new Dictionary<string, string>
    {
        ["DuckDuckGo"] = "https://duckduckgo.com/?q=",
        ["Google"] = "https://www.google.com/search?q=",
        ["Bing"] = "https://www.bing.com/search?q=",
        ["Ecosia"] = "https://www.ecosia.org/search?q=",
    };

    private static readonly Dictionary<string, (string Name, string Url)> Sites = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gh"] = ("GitHub", "https://github.com/search?q="),
        ["yt"] = ("YouTube", "https://www.youtube.com/results?search_query="),
        ["wiki"] = ("Wikipedia", "https://en.wikipedia.org/w/index.php?search="),
        ["maps"] = ("Google Maps", "https://www.google.com/maps/search/"),
        ["learn"] = ("Microsoft Learn", "https://learn.microsoft.com/search/?terms="),
        ["nuget"] = ("NuGet", "https://www.nuget.org/packages?q="),
    };

    public static Intent? Read(string input, DateTime now)
    {
        var text = input.Trim();
        if (text.Length == 0) return null;
        var space = text.IndexOf(' ');
        var word = (space < 0 ? text : text[..space]).ToLowerInvariant();
        var rest = space < 0 ? "" : text[(space + 1)..].Trim();

        switch (word)
        {
            case "timer" when Durations.TryParse(rest, out var length, out var label):
                return new Intent.StartTimer(length, label);
            case "todo" when rest.Length > 0:
                return new Intent.AddTodo(rest);
            case "event" when rest.Length > 0 && QuickAdd.Parse(rest, now) is { Start: not null } entry:
                return new Intent.AddEvent(entry);
            case "weather" or "temperature" or "temp":
                return new Intent.ShowWeather(rest.StartsWith("in ", StringComparison.OrdinalIgnoreCase) ? rest[3..].Trim() : rest);
        }
        if (rest.Length > 0 && Sites.TryGetValue(word, out var site))
            return new Intent.OpenUrl($"Search {site.Name} for “{rest}”", new Uri(site.Url + Uri.EscapeDataString(rest)));
        if (UnitConverter.TryConvert(text, out var converted)) return new Intent.Answer(converted, "Conversion");
        if (Calculator.TryEvaluate(text, out var value)) return new Intent.Answer(Calculator.Format(value), "Calculator");
        if (TryReadAddress(text, out var address)) return new Intent.OpenUrl($"Open {address.Host}", address);
        return null;
    }

    public static Uri WebSearch(string engine, string query)
        => new((Engines.TryGetValue(engine, out var url) ? url : Engines["DuckDuckGo"]) + Uri.EscapeDataString(query.Trim()));

    /// <summary>Only http and https count, so search can never start another program through a link.</summary>
    public static bool TryReadAddress(string text, [NotNullWhen(true)] out Uri? address)
    {
        address = null;
        if (text.Any(char.IsWhiteSpace)) return false;
        var full = text.Contains("://") ? text : "https://" + text;
        if (!Uri.TryCreate(full, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return false;
        var host = uri.Host;
        var end = host.LastIndexOf('.');
        // "report.docx" is a file and "3.5" is a number. Without a scheme only well known endings count.
        if (!text.Contains("://") && (end <= 0 || !CommonEndings.Contains(host[(end + 1)..]))) return false;
        address = uri;
        return true;
    }

    private static readonly HashSet<string> CommonEndings = new(StringComparer.OrdinalIgnoreCase)
        { "com", "org", "net", "io", "dev", "app", "eu", "at", "de", "ch", "uk", "gov", "edu", "co", "ai", "info", "bd" };
}
