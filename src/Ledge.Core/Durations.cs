using System.Globalization;
using System.Text.RegularExpressions;

namespace Ledge.Core;

/// <summary>Reads lengths of time people type, and writes them the way a countdown shows them.</summary>
public static partial class Durations
{
    private static readonly TimeSpan Longest = TimeSpan.FromHours(24);

    [GeneratedRegex(@"^(\d+(?:[.,]\d+)?)\s*(hours|hour|hrs|hr|h|minutes|minute|mins|min|m|seconds|second|secs|sec|s)(?![a-z])\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Part();

    [GeneratedRegex(@"^(\d{1,3}):([0-5]\d)(?!\d)\s*")]
    private static partial Regex Clock();

    [GeneratedRegex(@"^(\d+(?:[.,]\d+)?)(?![\d\w:.,])\s*")]
    private static partial Regex Bare();

    /// <summary>Reads a duration at the start of the text; what follows becomes the label. A bare number means minutes.</summary>
    public static bool TryParse(string input, out TimeSpan duration, out string label)
    {
        var rest = input.Trim();
        double seconds = 0;
        var clock = Clock().Match(rest);
        if (clock.Success)
        {
            seconds = int.Parse(clock.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(clock.Groups[2].Value, CultureInfo.InvariantCulture);
            rest = rest[clock.Length..];
        }
        else if (Part().Match(rest) is { Success: true })
        {
            while (Part().Match(rest) is { Success: true } part)
            {
                seconds += Number(part.Groups[1].Value) * char.ToLowerInvariant(part.Groups[2].Value[0]) switch { 'h' => 3600, 'm' => 60, _ => 1 };
                rest = rest[part.Length..];
            }
        }
        else if (Bare().Match(rest) is { Success: true } bare)
        {
            seconds = Number(bare.Groups[1].Value) * 60;
            rest = rest[bare.Length..];
        }

        label = rest.Trim();
        var valid = seconds >= 1 && seconds <= Longest.TotalSeconds;
        duration = valid ? TimeSpan.FromSeconds(seconds) : TimeSpan.Zero;
        return valid;
    }

    private static double Number(string text) => double.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);

    public static string Format(TimeSpan time)
    {
        // Rounded up, so a new ten minute timer starts at 10:00 and ends at 0:00.
        var seconds = (long)Math.Ceiling(Math.Max(0, time.TotalSeconds));
        return seconds >= 3600 ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}" : $"{seconds / 60}:{seconds % 60:00}";
    }
}

/// <summary>A countdown. It holds the moment it ends, so it survives a restart and cannot drift.</summary>
public sealed class Countdown
{
    public string Label { get; set; } = "";
    public TimeSpan Total { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public TimeSpan PausedWith { get; set; }

    public static Countdown Start(TimeSpan total, string label, DateTimeOffset now) => new() { Total = total, Label = label, EndsAt = now + total };

    public bool IsPaused => EndsAt is null;

    public TimeSpan Left(DateTimeOffset now)
    {
        var left = EndsAt is { } end ? end - now : PausedWith;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    public bool IsDone(DateTimeOffset now) => !IsPaused && Left(now) == TimeSpan.Zero;

    public double Progress(DateTimeOffset now) => Total <= TimeSpan.Zero ? 1 : Math.Clamp(1 - Left(now) / Total, 0, 1);

    public void TogglePause(DateTimeOffset now)
    {
        if (IsPaused)
        {
            EndsAt = now + PausedWith;
        }
        else
        {
            PausedWith = Left(now);
            EndsAt = null;
        }
    }

    public void Extend(TimeSpan by, DateTimeOffset now)
    {
        Total += by;
        if (IsPaused) PausedWith += by;
        else EndsAt = now + Left(now) + by;
    }
}
