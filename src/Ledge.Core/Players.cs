using System.Text.RegularExpressions;

namespace Ledge.Core;

/// <summary>What one player tells Windows about itself.</summary>
/// <param name="Current">Windows itself thinks this is the one that matters.</param>
public sealed record PlayerState(string Id, string Title, bool Playing, bool Current);

public sealed record Track(string Title, string Artist);

public static partial class Players
{
    /// <summary>
    /// Which of several players to show: one that plays goes before one that is paused, and then the one that
    /// was shown before, so the bar does not jump. Returns -1 if none has anything to show.
    /// </summary>
    public static int Pick(IReadOnlyList<PlayerState> players, string? shown)
    {
        var best = -1;
        var bestScore = -1;
        for (var i = 0; i < players.Count; i++)
        {
            var player = players[i];
            if (string.IsNullOrWhiteSpace(player.Title)) continue;
            var score = (player.Playing ? 4 : 0) + (player.Playing ? player.Current ? 2 : 0 : player.Id == shown ? 2 : 0) + (player.Current || player.Id == shown ? 1 : 0);
            if (score <= bestScore) continue;
            (best, bestScore) = (i, score);
        }
        return best;
    }

    /// <summary>Whether this is the play button of YouTube: "Pause (k)", "Pause keyboard shortcut k" and the like.</summary>
    public static bool IsPlayButton(string label, string shortcut)
        => shortcut == "k" || label.EndsWith("(k)", StringComparison.Ordinal) || (label.EndsWith(" k", StringComparison.Ordinal) && ButtonMeansPlaying(label) is not null);

    /// <summary>
    /// What the play button of a page says about it. A button that offers to pause belongs to something that plays.
    /// Null for a language that is not known here.
    /// </summary>
    public static bool? ButtonMeansPlaying(string label)
    {
        string[] pause = ["pause", "pausa", "pausar", "pausier", "pauze", "pauz", "anhalten", "mettre en pause", "пауз", "বিরতি", "পজ", "পস", "रोकें", "一時停止", "暂停", "暫停", "일시중지", "إيقاف", "duraklat"];
        string[] play = ["play", "wiedergabe", "wiedergeben", "abspielen", "lecture", "lire", "reproduc", "riproduci", "afspelen", "odtw", "смотреть", "воспроизв", "відтвор", "চালান", "প্লে", "चलाएं", "再生", "播放", "재생", "تشغيل", "oynat"];
        // Pause first: "Wiedergabe pausieren".
        if (pause.Any(w => label.Contains(w, StringComparison.OrdinalIgnoreCase))) return true;
        return play.Any(w => label.Contains(w, StringComparison.OrdinalIgnoreCase)) ? false : null;
    }

    [GeneratedRegex(@"^\(\d+\+?\)\s*")]
    private static partial Regex Unread();

    /// <summary>
    /// Reads a song from the title of a window, for players that Windows does not know about.
    /// Spotify writes "Artist - Song", and a browser "Video - YouTube - Name of the browser".
    /// </summary>
    public static Track? FromWindow(string title, string program)
    {
        var name = program[(program.LastIndexOfAny(['\\', '/']) + 1)..];
        if (name.Equals("Spotify.exe", StringComparison.OrdinalIgnoreCase))
        {
            var dash = title.IndexOf(" - ", StringComparison.Ordinal);
            return dash > 0 && dash + 3 < title.Length ? new Track(title[(dash + 3)..].Trim(), title[..dash].Trim()) : null;
        }
        foreach (var site in new[] { "YouTube Music", "YouTube" })
        {
            var at = title.LastIndexOf(" - " + site, StringComparison.Ordinal);
            if (at <= 0) at = title.LastIndexOf(" | " + site, StringComparison.Ordinal);
            if (at <= 0) continue;
            var song = Unread().Replace(title[..at], "").Trim();
            return song.Length > 0 ? new Track(song, site) : null;
        }
        return null;
    }
}
