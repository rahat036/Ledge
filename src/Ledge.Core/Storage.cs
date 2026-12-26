using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ledge.Core;

/// <summary>Turns bytes into something only this user can read. On Windows this is DPAPI.</summary>
public interface IProtector
{
    byte[] Protect(byte[] data);
    byte[] Unprotect(byte[] data);
}

/// <summary>Small JSON files, written so that a crash or power cut leaves either the old or the new version.</summary>
public sealed class JsonFile<T>(string path, IProtector? protector = null) where T : new()
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, RespectNullableAnnotations = true, Converters = { new JsonStringEnumConverter() } };

    public T Load()
    {
        if (!File.Exists(path)) return new T();
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (protector is not null) bytes = protector.Unprotect(bytes);
            return JsonSerializer.Deserialize<T>(bytes, Options) ?? new T();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or System.Security.Cryptography.CryptographicException)
        {
            // Kept, because the next save would otherwise destroy whatever can still be rescued.
            File.Move(path, path + ".bad", true);
            return new T();
        }
    }

    public void Save(T value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        SafeFile.Write(path, protector is null ? bytes : protector.Protect(bytes));
    }
}

public static class SafeFile
{
    public static void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var next = path + ".tmp";
        using (var file = new FileStream(next, FileMode.Create, FileAccess.Write))
        {
            file.Write(bytes);
            file.Flush(true);
        }
        File.Move(next, path, true);
    }
}

public enum BarEdge { Bottom, Top }
public enum ThemeChoice { System, Dark, Light }

public sealed class Settings
{
    public bool Welcomed { get; set; }
    public bool ReplaceTaskbar { get; set; }
    public bool TakeWinKey { get; set; }
    public bool TakeWinV { get; set; }
    public bool TakeWinA { get; set; }
    public bool TakeAltTab { get; set; }
    public BarEdge Edge { get; set; } = BarEdge.Bottom;
    public bool EveryScreen { get; set; } = true;
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;
    public string AccentColor { get; set; } = "Wallpaper";
    public bool Glass { get; set; } = true;
    public bool Animate { get; set; } = true;
    public bool ShowStats { get; set; } = true;
    public bool KeepClipboard { get; set; } = true;
    public string SearchEngine { get; set; } = "DuckDuckGo";
    public bool Fahrenheit { get; set; }
    public Place? Place { get; set; }
    public bool UseAi { get; set; }
    public string TranslateTo { get; set; } = "English";
    public List<PinnedApp>? Pins { get; set; }
    public Dictionary<string, int> Launches { get; set; } = [];

    [JsonIgnore]
    public KeyOptions Keys => new(TakeWinKey, TakeWinV, TakeWinA, TakeAltTab);
}

/// <param name="Id">An application user model id or the path of a program.</param>
public sealed record PinnedApp(string Id, string Name);
public sealed record Place(string Name, double Latitude, double Longitude);

public sealed class TodoItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public sealed class CalendarEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public DateTime Start { get; set; }
    public bool AllDay { get; set; }
    public bool Reminded { get; set; }
}

/// <summary>To-dos, events and the running timer.</summary>
public sealed class Agenda
{
    public static readonly TimeSpan RemindBefore = TimeSpan.FromMinutes(10);

    public List<TodoItem> Todos { get; set; } = [];
    public List<CalendarEvent> Events { get; set; } = [];
    public Countdown? Timer { get; set; }

    /// <summary>Adds an event if the line names a date or time, otherwise a to-do.</summary>
    public CalendarEvent? Add(string line, DateTime now)
    {
        var entry = QuickAdd.Parse(line, now);
        if (entry.Start is null)
        {
            if (entry.Title.Length > 0) Todos.Insert(0, new TodoItem { Text = entry.Title });
            return null;
        }
        return AddEvent(entry);
    }

    public CalendarEvent AddEvent(QuickEntry entry)
    {
        var added = new CalendarEvent { Title = entry.Title, Start = entry.Start!.Value, AllDay = entry.AllDay };
        Events.Add(added);
        Events.Sort((a, b) => a.Start.CompareTo(b.Start));
        return added;
    }

    public IEnumerable<CalendarEvent> On(DateTime day) => Events.Where(e => e.Start.Date == day.Date);

    public CalendarEvent? NextToday(DateTime now) => Events.FirstOrDefault(e => !e.AllDay && e.Start >= now && e.Start.Date == now.Date);

    /// <summary>Events that are about to start. Each is returned once, and never after it has started.</summary>
    public List<CalendarEvent> TakeReminders(DateTime now)
    {
        var due = Events.Where(e => !e.AllDay && !e.Reminded && e.Start > now && e.Start - now <= RemindBefore).ToList();
        due.ForEach(e => e.Reminded = true);
        return due;
    }
}

public static class MonthGrid
{
    /// <summary>The six weeks a calendar page shows.</summary>
    public static DateTime[] Days(DateTime month, DayOfWeek firstDay)
    {
        var first = new DateTime(month.Year, month.Month, 1);
        var start = first.AddDays(-(((int)first.DayOfWeek - (int)firstDay + 7) % 7));
        return [.. Enumerable.Range(0, 42).Select(i => start.AddDays(i))];
    }
}
