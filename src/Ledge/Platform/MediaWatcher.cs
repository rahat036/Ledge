using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.Core;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using Sessions = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace Ledge.Platform;

internal sealed record NowPlaying(string Title, string Artist, bool Playing, TimeSpan Position, TimeSpan Length, ImageSource? Cover, DateTimeOffset At, bool CanNext = true, bool CanPrevious = true)
{
    /// <summary>Players report their position only now and then, so it is carried on in between.</summary>
    public TimeSpan PositionAt(DateTimeOffset now)
    {
        var position = Playing && At != default ? Position + (now - At) : Position;
        return position < TimeSpan.Zero ? TimeSpan.Zero : position > Length ? Length : position;
    }
}

/// <summary>
/// What plays right now, in any player that tells Windows about it. It listens for changes, and also asks again when
/// told to, because some players and browsers announce themselves late or not at all.
/// </summary>
/// <param name="trouble">Hears why the players cannot be reached, or null when they can.</param>
internal sealed class MediaWatcher(Action<NowPlaying?> changed, Action<string?> trouble)
{
    private readonly SemaphoreSlim _one = new(1);
    private Sessions? _sessions;
    private Session? _session;
    private string? _shown;
    private string _coverOf = "";
    private ImageSource? _cover;
    private int _coverTries;
    private volatile bool _again;
    private int _failures;
    private int _wish;

    /// <summary>The player to tell when Windows knows none.</summary>
    public IWindowPlayer? Other { get; set; }

    // A player that hangs must not take the others with it.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    /// <summary>How the last button press went, for the report in the player.</summary>
    public string LastPress { get; private set; } = "none yet";

    /// <summary>Asks all players. Only one question runs at a time; what happens meanwhile is asked once more afterwards.</summary>
    public async Task RefreshAsync()
    {
        _again = true;
        if (!await _one.WaitAsync(0).ConfigureAwait(false)) return;
        try
        {
            while (_again)
            {
                _again = false;
                await Task.Run(ReadAsync).ConfigureAwait(false);
            }
        }
        finally
        {
            _one.Release();
        }
    }

    private void OnChange(object sender, object args) => _ = RefreshAsync();

    private async Task ReadAsync()
    {
        try
        {
            if (_sessions is null)
            {
                _sessions = await Sessions.RequestAsync().AsTask().WaitAsync(Patience);
                _sessions.CurrentSessionChanged += OnChange;
                _sessions.SessionsChanged += OnChange;
            }

            var current = _sessions.GetCurrentSession()?.SourceAppUserModelId;
            var found = new List<(Session Session, GlobalSystemMediaTransportControlsSessionMediaProperties About, PlayerState State)>();
            foreach (var session in _sessions.GetSessions())
            {
                try
                {
                    var about = await session.TryGetMediaPropertiesAsync().AsTask().WaitAsync(Patience);
                    if (about is null) continue;
                    var id = session.SourceAppUserModelId ?? "";
                    found.Add((session, about, new PlayerState(id, about.Title ?? "", session.GetPlaybackInfo()?.PlaybackStatus == Status.Playing, id == current)));
                }
                catch (Exception e)
                {
                    // One player that is just closing must not hide the others.
                    Log.Write("one player", e);
                }
            }

            _failures = 0;
            trouble(null);
            var pick = Players.Pick([.. found.Select(f => f.State)], _shown);
            Follow(pick < 0 ? null : found[pick].Session);
            if (pick < 0)
            {
                changed(null);
                return;
            }
            var (player, song, state) = found[pick];
            _shown = state.Id;
            await UpdateCoverAsync(song, state).ConfigureAwait(false);

            var line = player.GetTimelineProperties();
            // Some players leave the time empty, which would put the position centuries ahead.
            var known = line is not null && line.LastUpdatedTime.Year >= 2000;
            var can = player.GetPlaybackInfo()?.Controls;
            var length = line is null ? TimeSpan.Zero : line.EndTime - line.StartTime;
            changed(new NowPlaying(song.Title, song.Artist ?? "", state.Playing, line?.Position ?? TimeSpan.Zero, length > TimeSpan.Zero ? length : TimeSpan.Zero, _cover, known ? line!.LastUpdatedTime : default,
                can?.IsNextEnabled ?? true, can is null || can.IsPreviousEnabled || can.IsPlaybackPositionEnabled));
        }
        catch (Exception e)
        {
            // Only once in a while, or the log would hold nothing else.
            if (_failures++ % 300 == 0) Log.Write("media", e);
            Follow(null);
            _sessions = null;
            trouble($"Windows does not share its media controls (0x{e.HResult:X8})");
            changed(null);
        }
    }

    /// <summary>The picture is only decoration: the song is shown with or without it.</summary>
    private async Task UpdateCoverAsync(GlobalSystemMediaTransportControlsSessionMediaProperties song, PlayerState state)
    {
        const int most = 6;
        var key = $"{state.Id}\n{song.Title}\n{song.Artist}";
        if (key != _coverOf) (_coverOf, _cover, _coverTries) = (key, null, 0);
        // It often comes a moment after the title.
        if (_cover is not null || _coverTries >= most) return;
        _coverTries++;
        try { _cover = await ReadCoverAsync(song.Thumbnail).WaitAsync(Patience).ConfigureAwait(false); }
        catch (Exception e) { if (_coverTries == most) Log.Write("cover", e); }
    }

    private void Follow(Session? session)
    {
        // Always the newest one. A browser makes a new session for the next video, and the old one no longer listens.
        if (ReferenceEquals(_session, session)) return;
        if (_session is { } old)
        {
            try
            {
                old.MediaPropertiesChanged -= OnChange;
                old.PlaybackInfoChanged -= OnChange;
                old.TimelinePropertiesChanged -= OnChange;
            }
            catch (Exception e)
            {
                // It has gone already.
                Log.Write("old player", e);
            }
        }
        _session = session;
        if (session is null) return;
        session.MediaPropertiesChanged += OnChange;
        session.PlaybackInfoChanged += OnChange;
        session.TimelinePropertiesChanged += OnChange;
    }

    private static async Task<ImageSource?> ReadCoverAsync(IRandomAccessStreamReference? reference)
    {
        const uint largest = 8 << 20;
        if (reference is null) return null;
        using var stream = await reference.OpenReadAsync();
        if (stream.Size is 0 or > largest) return null;
        using var reader = new DataReader(stream);
        await reader.LoadAsync((uint)stream.Size);
        var bytes = new byte[stream.Size];
        reader.ReadBytes(bytes);
        return Pictures.Decode(bytes, 560);
    }

    /// <summary>What Windows says about its players, in words, to find out why one is missing. No song names.</summary>
    public static async Task<string> DescribeAsync()
    {
        try
        {
            var sessions = await Sessions.RequestAsync().AsTask().WaitAsync(Patience);
            var current = sessions.GetCurrentSession()?.SourceAppUserModelId;
            var lines = new List<string>();
            foreach (var session in sessions.GetSessions())
            {
                string about;
                try
                {
                    var song = await session.TryGetMediaPropertiesAsync().AsTask().WaitAsync(Patience);
                    about = $"{session.GetPlaybackInfo()?.PlaybackStatus}, title: {(string.IsNullOrEmpty(song?.Title) ? "missing" : "yes")}, picture: {(song?.Thumbnail is null ? "no" : "yes")}, takes: {Takes(session)}";
                }
                catch (Exception e)
                {
                    about = $"{e.GetType().Name} 0x{e.HResult:X8}";
                }
                lines.Add($"{session.SourceAppUserModelId}: {about}{(session.SourceAppUserModelId == current ? " (current)" : "")}");
            }
            return lines.Count == 0 ? "Windows answers, but no player has announced itself." : string.Join('\n', lines);
        }
        catch (Exception e)
        {
            return $"Windows does not answer: {e.GetType().Name} 0x{e.HResult:X8}";
        }
    }

    private static string Takes(Session session)
    {
        if (session.GetPlaybackInfo()?.Controls is not { } can) return "nothing";
        var all = new[] { (can.IsPlayEnabled, "play"), (can.IsPauseEnabled, "pause"), (can.IsPlayPauseToggleEnabled, "toggle"), (can.IsNextEnabled, "next"), (can.IsPreviousEnabled, "previous"), (can.IsPlaybackPositionEnabled, "seek") };
        return string.Join(' ', all.Where(c => c.Item1).Select(c => c.Item2));
    }

    private const ushort NextKey = 0xB0, PreviousKey = 0xB1, PlayPauseKey = 0xB3;

    /// <summary>Only what was pressed last counts, however fast the user clicks.</summary>
    public async Task SetPlayingAsync(bool playing)
    {
        var wish = Interlocked.Increment(ref _wish);
        var how = "no player known, media key sent";
        Task<string> SetAsync(IPlayer player) => Task.Run(() => Playback.SetPlayingAsync(player, playing, () => KeyboardHook.SendKey(PlayPauseKey), () => wish != _wish, Task.Delay));
        try
        {
            if (_session is { } session)
                how = await SetAsync(new Player(session));
            else if (Other is { } other)
                how = $"{other.Kind}, {await SetAsync(other)}";
            else
                KeyboardHook.SendKey(PlayPauseKey);
        }
        catch (Exception e)
        {
            Log.Write("play or pause", e);
            how = $"{e.GetType().Name} 0x{e.HResult:X8}";
        }
        LastPress = $"{(playing ? "play" : "pause")}: {how}";
        await RefreshAsync();
    }

    public Task NextAsync() => TellAsync("next", o => o.NextAsync(), s => s.TrySkipNextAsync().AsTask(), NextKey);

    /// <summary>A single video has nothing before it. Then this goes back to its beginning.</summary>
    public Task PreviousAsync() => TellAsync("previous", o => o.PreviousAsync(),
        s => s.GetPlaybackInfo()?.Controls is { IsPreviousEnabled: false, IsPlaybackPositionEnabled: true }
            ? s.TryChangePlaybackPositionAsync(0).AsTask()
            : s.TrySkipPreviousAsync().AsTask(), PreviousKey);

    public Task SeekAsync(TimeSpan position) => TellAsync("seek", null, s => s.TryChangePlaybackPositionAsync(position.Ticks).AsTask(), 0);

    /// <summary>Tells the player that is shown. If it does not listen, the media key of the keyboard does the same.</summary>
    private async Task TellAsync(string what, Func<IWindowPlayer, Task<bool>>? tellOther, Func<Session, Task<bool>> tell, ushort key)
    {
        var how = "no player known";
        var done = false;
        try
        {
            if (_session is { } session)
            {
                done = await tell(session).WaitAsync(Patience);
                how = done ? "accepted" : "refused";
            }
            else if (Other is { } other && tellOther is not null)
            {
                done = await Task.Run(() => tellOther(other)).WaitAsync(Patience);
                how = $"{other.Kind}, {(done ? "accepted" : "refused")}";
            }
        }
        catch (TimeoutException)
        {
            // It may still do it, and then the key would skip two songs.
            (done, how) = (true, "no answer");
        }
        catch (Exception e)
        {
            Log.Write(what, e);
            how = $"{e.GetType().Name} 0x{e.HResult:X8}";
        }
        if (!done && key != 0)
        {
            KeyboardHook.SendKey(key);
            how += ", media key sent";
        }
        LastPress = $"{what}: {how}";
        await Task.Delay(250);
        await RefreshAsync();
    }

    private sealed class Player(Session session) : IPlayer
    {
        public bool? Playing => session.GetPlaybackInfo()?.PlaybackStatus switch
        {
            Status.Playing => true,
            Status.Paused or Status.Stopped => false,
            _ => null,
        };

        public Task<bool> SetAsync(bool playing) => Try(playing ? session.TryPlayAsync : session.TryPauseAsync);
        public Task<bool> ToggleAsync() => Try(session.TryTogglePlayPauseAsync);

        private static async Task<bool> Try(Func<global::Windows.Foundation.IAsyncOperation<bool>> ask)
        {
            // No answer in time is no refusal: it may still come, so it is only watched whether the player follows.
            try { return await ask().AsTask().WaitAsync(Patience); }
            catch (TimeoutException) { return true; }
            catch (Exception e)
            {
                Log.Write("player", e);
                return false;
            }
        }
    }
}

internal static class Pictures
{
    public static BitmapSource? Decode(byte[] bytes, int width)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (width > 0) image.DecodePixelWidth = width;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    public static byte[] ToPng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
