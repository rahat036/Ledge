using Ledge.Core;

namespace Ledge.Platform;

/// <summary>Spotify when Windows does not know it. It listens to the media commands that keyboards send to a window.</summary>
internal sealed class SpotifyWindow(nint window) : IWindowPlayer
{
    private const uint AppCommand = 0x319;
    private const int NextSong = 11, PreviousSong = 12, PlayPause = 14;

    public string Kind => "Spotify window";
    public bool CanNext => true;
    public bool CanPrevious => true;
    /// <summary>It has the song in its title only while it plays.</summary>
    public bool? Playing => Native.IsWindow(window) ? Players.FromWindow(Native.TextOf(window), "Spotify.exe") is not null : null;

    public Task<bool> SetAsync(bool playing) => Send(PlayPause);
    // It did not listen, so the key of the keyboard is next.
    public Task<bool> ToggleAsync() => Task.FromResult(false);
    public Task<bool> NextAsync() => Send(NextSong);
    public Task<bool> PreviousAsync() => Send(PreviousSong);

    private Task<bool> Send(int command) => Task.FromResult(Native.PostMessage(window, AppCommand, window, command << 16));
}

/// <summary>Remembers the player of a window, because looking for it on a page takes time.</summary>
internal sealed class WindowPlayers
{
    private (nint Window, string Title) _of;
    private IWindowPlayer? _player;
    private DateTime _nextLook;
    private int _looks;

    /// <summary>Null as long as the page has not been read. It is asked again later, but less and less often.</summary>
    public IWindowPlayer? For(OpenWindow window, string title)
    {
        if (window.Path.EndsWith("Spotify.exe", StringComparison.OrdinalIgnoreCase)) return new SpotifyWindow(window.Handle);
        if (_of.Window != window.Handle || _of.Title != title) (_of, _looks, _nextLook) = ((window.Handle, title), 0, default);
        if (_player is PagePlayer { IsAlive: true } && _of.Window == window.Handle && _looks > 0) return _player;

        if (DateTime.UtcNow < _nextLook) return null;
        _looks++;
        _nextLook = DateTime.UtcNow.AddSeconds(_looks < 6 ? 1 : 20);
        try { _player = PagePlayer.Find(window.Handle); }
        catch (Exception e)
        {
            Log.Write("page", e);
            _player = null;
        }
        return _player;
    }
}
