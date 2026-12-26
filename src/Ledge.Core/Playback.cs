namespace Ledge.Core;

/// <summary>What can be asked of a player.</summary>
public interface IPlayer
{
    /// <summary>Whether it plays right now, or null if it does not say.</summary>
    bool? Playing { get; }
    /// <summary>Asks for one or the other. False if the player does not take it.</summary>
    Task<bool> SetAsync(bool playing);
    Task<bool> ToggleAsync();
}

public static class Playback
{
    /// <summary>
    /// Makes a player play or pause. "Play" and "pause" come before "the other one", because asking twice for the
    /// same does no harm, while two toggles undo each other. The next way is tried only if the player has not followed.
    /// </summary>
    /// <param name="key">The media key of the keyboard, the last way there is.</param>
    /// <param name="outdated">Whether the user has asked for something else meanwhile.</param>
    /// <returns>What happened, in words.</returns>
    public static async Task<string> SetPlayingAsync(IPlayer player, bool playing, Action key, Func<bool> outdated, Func<TimeSpan, Task> wait)
    {
        if (player.Playing == playing) return "was so already";
        var taken = await player.SetAsync(playing).ConfigureAwait(false);
        if (taken && await FollowsAsync(player, playing, 1500, wait).ConfigureAwait(false)) return "followed";
        if (outdated()) return "asked again";
        var toggled = await player.ToggleAsync().ConfigureAwait(false);
        if (toggled && await FollowsAsync(player, playing, 1500, wait).ConfigureAwait(false)) return "followed the toggle";
        if (outdated()) return "asked again";
        if (taken || toggled) return "accepted, but did not follow";
        key();
        return "refused, media key sent";
    }

    private static async Task<bool> FollowsAsync(IPlayer player, bool playing, int milliseconds, Func<TimeSpan, Task> wait)
    {
        const int step = 100;
        for (var waited = 0; ; waited += step)
        {
            if (player.Playing == playing) return true;
            if (waited >= milliseconds) return false;
            await wait(TimeSpan.FromMilliseconds(step)).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// What the user has just asked for. It is shown at once and kept until the player says the same, because for a
/// moment players still report how it was before. After a while the player is believed in any case.
/// </summary>
public sealed class PlayWish
{
    private bool _playing;
    private DateTimeOffset _until;

    public void Make(bool playing, DateTimeOffset now, TimeSpan patience) => (_playing, _until) = (playing, now + patience);

    public void Forget() => _until = default;

    public bool Show(bool reported, DateTimeOffset now)
    {
        if (now >= _until || reported == _playing)
        {
            Forget();
            return reported;
        }
        return _playing;
    }
}
