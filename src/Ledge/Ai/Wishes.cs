using System.Globalization;
using System.Windows;
using Ledge.Core;
using Ledge.Platform;
using Ledge.UI;

namespace Ledge.Ai;

/// <summary>Turns what the model understood into one line that says what will happen. It happens when the user presses Enter.</summary>
internal static class Wishes
{
    /// <summary>Null when there is nothing to do, such as an app that is not there.</summary>
    public static Result? Offer(Wish wish, string said, Shell shell, Action close)
    {
        Result Make(string symbol, string title, string kind, Action act, string detail = "")
            => new(title, kind, () => { act(); close(); }) { Symbol = symbol, Detail = detail };

        switch (wish)
        {
            case Wish.Todo { Text: var text }:
                return Make("check", $"Add “{text}”", "To-do", () => { shell.Agenda.Todos.Insert(0, new TodoItem { Text = text }); shell.SaveAgenda(); });
            case Wish.Event { Entry: var entry }:
                return Make("calendar", $"Add “{entry.Title}”", "Event", () => { shell.Agenda.AddEvent(entry); shell.SaveAgenda(); }, entry.Start!.Value.ToString(entry.AllDay ? "D" : "f", CultureInfo.CurrentCulture));
            case Wish.Timer { Length: var length, Label: var label }:
                return Make("timer", $"Start a timer for {Durations.Format(length)}", "Timer", () => shell.StartTimer(length, label), label);
            case Wish.Media { Act: var act }:
                var words = act switch { MediaAct.Play => "Play", MediaAct.Pause => "Pause", MediaAct.Next => "Next song", _ => "Previous song" };
                return Make(act switch { MediaAct.Play => "play", MediaAct.Pause => "pause", MediaAct.Next => "next", _ => "previous" }, words, "Player", () => _ = act switch
                {
                    MediaAct.Next => shell.Media.NextAsync(),
                    MediaAct.Previous => shell.Media.PreviousAsync(),
                    _ => shell.SetPlayingAsync(act == MediaAct.Play),
                }, shell.Live.Media?.Title ?? "");
            case Wish.Volume { Muted: { } muted }:
                return Make(muted ? "mute" : "volume", muted ? "Mute the sound" : "Turn the sound on", "Sound", () => shell.SetVolume(null, muted));
            case Wish.Volume volume:
                var level = Math.Clamp(volume.Percent ?? (int)Math.Round(shell.Live.VolumeLevel) + volume.Step, 0, 100);
                return Make("volume", $"Set the volume to {level}%", "Sound", () => shell.SetVolume(level, false));
            case Wish.Brightness bright:
                var how = bright.Percent is { } percent ? $"Set the brightness to {percent}%" : bright.Step > 0 ? "Make the screen brighter" : "Make the screen darker";
                return Make("sun", how, "Screen", () => Task.Run(() =>
                {
                    if (bright.Percent is { } wanted) Brightness.Set(wanted);
                    // Never so dark that nothing can be seen.
                    else if (Brightness.Get() is { } now) Brightness.Set(Math.Clamp(now + bright.Step, 10, 100));
                }));
            case Wish.Look { Dark: var dark }:
                return Make(dark ? "moon" : "sun", dark ? "Use the dark theme" : "Use the light theme", "Ledge", () =>
                {
                    shell.Settings.Theme = dark ? ThemeChoice.Dark : ThemeChoice.Light;
                    Theme.Apply(shell.Settings);
                    shell.SaveSettings();
                });
            case Wish.Open { App: var name }:
                const int goodEnough = 400;
                // The model may translate the name, so the words of the user count as well: "Taschenrechner", not "Calculator".
                var names = said.Split([' ', ',', '.', '?', '!'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).Prepend(name).ToList();
                return shell.Catalog.Select(a => (App: a, Score: names.Max(n => Math.Max(Fuzzy.Score(a.Name, n), Fuzzy.Score(n, a.Name))))).Where(a => a.Score >= goodEnough).OrderByDescending(a => a.Score).FirstOrDefault() is { App: { } app }
                    ? new Result($"Open {app.Name}", "App", () => shell.Launch(app.Id)) { Target = app.Id, IsApp = true } : null;
            case Wish.Web { Words: var words2 }:
                return Make("globe", $"Search the web for “{words2}”", shell.Settings.SearchEngine, () => Apps.Open(Intents.WebSearch(shell.Settings.SearchEngine, words2)));
            default:
                return null;
        }
    }
}

/// <summary>What can be done with a text from the clipboard.</summary>
internal static class TextWork
{
    /// <summary>More does not fit into what a small model can keep in mind.</summary>
    public const int Longest = 6000;

    public static readonly string[] Languages = ["English", "German", "French", "Spanish", "Italian"];

    public static string Translate(string language) => $"Translate the user's text into {language}. Keep names, numbers, dates and the layout. Reply with the translation only.";
    public const string Summarise = "Summarise the user's text in two or three short sentences, in the same language as the text. Use only what the text says. Keep names, amounts and dates exactly. Reply with the summary only.";
    public const string Correct = "Correct the spelling and grammar of the user's text. Change nothing else, and keep its language. Reply with the corrected text only.";
}
