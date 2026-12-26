using System.Text.RegularExpressions;

namespace Ledge.Core;

public enum ClipKind { Text, Link, Color, Files, Image }

public sealed class Clip
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ClipKind Kind { get; set; }
    /// <summary>The text, or one path per line. For a picture its size, such as 1920 × 1080.</summary>
    public string Text { get; set; } = "";
    /// <summary>For a picture: a fingerprint of its content, which is also the name of its file.</summary>
    public string? Image { get; set; }
    public DateTimeOffset CopiedAt { get; set; }
    public bool Pinned { get; set; }
}

/// <summary>What was copied, newest first. Pinned entries stay until they are removed by hand.</summary>
public sealed partial class ClipboardHistory
{
    public const int LongestText = 100_000;
    public int MostEntries { get; set; } = 150;
    public int MostImages { get; set; } = 40;

    public List<Clip> Clips { get; set; } = [];

    [GeneratedRegex(@"^#(?:[0-9a-f]{3}|[0-9a-f]{6})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HexColor();

    public static ClipKind KindOf(string text)
    {
        var trimmed = text.Trim();
        if (HexColor().IsMatch(trimmed)) return ClipKind.Color;
        return trimmed.Contains("://") && Intents.TryReadAddress(trimmed, out _) ? ClipKind.Link : ClipKind.Text;
    }

    /// <summary>Returns the fingerprints of pictures that are no longer needed.</summary>
    public List<string> AddText(string text, DateTimeOffset now)
        => string.IsNullOrWhiteSpace(text) || text.Length > LongestText ? [] : Add(new Clip { Kind = KindOf(text), Text = text, CopiedAt = now });

    public List<string> AddFiles(IReadOnlyCollection<string> paths, DateTimeOffset now)
        => paths.Count == 0 ? [] : Add(new Clip { Kind = ClipKind.Files, Text = string.Join('\n', paths), CopiedAt = now });

    public List<string> AddImage(string fingerprint, string size, DateTimeOffset now)
        => Add(new Clip { Kind = ClipKind.Image, Text = size, Image = fingerprint, CopiedAt = now });

    private List<string> Add(Clip clip)
    {
        var same = Clips.FindIndex(c => c.Kind == clip.Kind && c.Text == clip.Text && c.Image == clip.Image);
        if (same >= 0)
        {
            clip.Id = Clips[same].Id;
            clip.Pinned = Clips[same].Pinned;
            Clips.RemoveAt(same);
        }
        Clips.Insert(0, clip);
        return Trim();
    }

    private List<string> Trim()
    {
        var gone = new List<string>();
        int entries = 0, images = 0;
        Clips.RemoveAll(c =>
        {
            if (c.Pinned) return false;
            var tooMany = ++entries > MostEntries || (c.Kind == ClipKind.Image && ++images > MostImages);
            if (tooMany && c.Image is not null) gone.Add(c.Image);
            return tooMany;
        });
        return gone;
    }

    public string? Remove(Guid id)
    {
        var clip = Clips.Find(c => c.Id == id);
        if (clip is not null) Clips.Remove(clip);
        return clip?.Image;
    }

    /// <summary>Forgets everything that is not pinned.</summary>
    public List<string> Clear()
    {
        var gone = Clips.Where(c => !c.Pinned && c.Image is not null).Select(c => c.Image!).ToList();
        Clips.RemoveAll(c => !c.Pinned);
        return gone;
    }

    /// <summary>Pinned entries first, then the newest.</summary>
    public IEnumerable<Clip> Find(string query, ClipKind? kind = null)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Clips
            .Where(c => kind is null || c.Kind == kind)
            .Where(c => words.All(w => c.Text.Contains(w, StringComparison.OrdinalIgnoreCase) || c.Kind.ToString().Equals(w, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(c => c.Pinned);
    }
}
