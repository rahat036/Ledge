using System.Media;
using System.Windows;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Platform;
using Ledge.UI;
using Microsoft.Win32;

namespace Ledge;

internal enum PanelKind { Start, Home, Media, Clipboard, Quick, Settings, About }

/// <summary>Holds everything together: what is known, the bars, the open panel and the keyboard.</summary>
internal sealed class Shell : IDisposable
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly bool _demo;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly JsonFile<Settings> _settingsFile = new(Path.Combine(AppFolders.Data, "settings.json"));
    private readonly JsonFile<Agenda> _agendaFile = new(Path.Combine(AppFolders.Data, "agenda.json"));
    private readonly List<BarWindow> _bars = [];
    private readonly DispatcherTimer _second = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _windowsChanged = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly LoadMeter _meter = new();
    private readonly WeatherClient _weatherClient;
    private readonly MediaWatcher _media;

    private KeyboardHook? _keys;
    private WindowWatcher? _watcher;
    private Window? _panel;
    private PanelKind _panelKind;
    private DateTime _panelClosed, _nextWeather, _peekUntil;
    private Switcher? _switcher;
    private TrayIcon? _tray;
    private Native.Point _peekFrom;
    private bool _measuring, _guessing, _disposed;
    private Guess? _guess;
    private readonly WindowPlayers _windowPlayers = new();
    private readonly PlayWish _wish = new();
    private int _ticks;
    private nint _front;
    private readonly List<nint> _recent = [];

    public bool IsDemo => _demo;
    public Ai.Ai Ai { get; }
    public Settings Settings { get; }
    public Agenda Agenda { get; }
    public Live Live { get; }
    public ClipboardWatcher Clipboard { get; }
    public MediaWatcher Media => _media;
    public WeatherClient Weather => _weatherClient;
    public IReadOnlyList<PinnedApp> Catalog { get; private set; } = [];
    public event Action? CatalogChanged;

    public Shell(bool demo)
    {
        _demo = demo;
        Settings = demo ? new Settings { Welcomed = true } : _settingsFile.Load();
        Agenda = demo ? new Agenda() : _agendaFile.Load();
        Live = new Live(Settings, Agenda);
        Ai = new Ai.Ai(Settings, demo);
        Clipboard = new ClipboardWatcher(Settings.KeepClipboard && !demo);

        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Ledge/{typeof(Shell).Assembly.GetName().Version?.ToString(3)}");
        _weatherClient = new WeatherClient(http);
        _media = new MediaWatcher(
            now => _dispatcher.BeginInvoke(() => ShowMedia(now)),
            why => _dispatcher.BeginInvoke(() => Live.MediaTrouble = why));
    }

    public void Start()
    {
        // Something left from a run that ended badly.
        if (Taskbar.IsHidden && !Settings.ReplaceTaskbar) Taskbar.Restore();

        Theme.Apply(Settings);
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;

        if (_demo) Demo.Fill(this);
        ApplyTaskbar();
        ApplyKeys();
        RebuildBars();
        LoadCatalog();

        _watcher = new WindowWatcher(() => { if (!_windowsChanged.IsEnabled) _windowsChanged.Start(); });
        _windowsChanged.Tick += (_, _) =>
        {
            _windowsChanged.Stop();
            RefreshApps();
            AvoidFullScreen();
        };
        if (!_demo) _tray = new TrayIcon(() => Toggle(PanelKind.Settings), ShowTrayMenu);
        _second.Tick += (_, _) => Tick();
        _second.Start();
        Tick();
        RefreshApps();

        if (!Settings.Welcomed) new WelcomeWindow(this).Show();
    }

    // ---- once a second

    private void Tick()
    {
        var now = DateTimeOffset.Now;
        if (Agenda.Timer is { } timer && timer.IsDone(now))
        {
            Agenda.Timer = null;
            SaveAgenda();
            Notify(new Notice("timer", "Time is up", timer.Label, now.AddMinutes(2)));
        }
        foreach (var due in Agenda.TakeReminders(now.LocalDateTime))
        {
            SaveAgenda();
            Notify(new Notice("calendar", due.Title, $"at {due.Start:t}", now.AddMinutes(1)));
        }
        Live.Tick();
        AvoidFullScreen();
        KeepTaskbarAway();
        if (_demo) return;

        if (_ticks % 2 == 0) _ = _media.RefreshAsync();
        if (_ticks++ % 2 == 0) Measure();
        if (_ticks % 5 == 0) RefreshApps();
        if (Settings.Place is not null && DateTime.UtcNow >= _nextWeather) _ = RefreshWeatherAsync();
    }

    private void Notify(Notice notice)
    {
        Live.Notice = notice;
        SystemSounds.Exclamation.Play();
    }

    private void Measure()
    {
        if (_measuring) return;
        _measuring = true;
        Task.Run(() => (Load: _meter.Read(), Volume: Audio.Get(), Battery: Power.Battery())).ContinueWith(t =>
        {
            _measuring = false;
            if (t.IsFaulted)
            {
                Log.Write("load", t.Exception!.GetBaseException());
                return;
            }
            Live.Load = t.Result.Load;
            Live.Battery = t.Result.Battery;
            Live.Volume = t.Result.Volume;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public async Task RefreshWeatherAsync()
    {
        if (Settings.Place is not { } place) return;
        // Also after a failure: a computer without network should not ask every second.
        _nextWeather = DateTime.UtcNow.AddMinutes(20);
        try
        {
            var report = await _weatherClient.GetAsync(place);
            if (Settings.Place == place) Live.Weather = report;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            _nextWeather = DateTime.UtcNow.AddMinutes(2);
            Log.Write("weather", e);
        }
    }

    // ---- the Windows taskbar

    public void ApplyTaskbar()
    {
        if (_demo) return;
        if (Settings.ReplaceTaskbar)
        {
            Live.Peeking = false;
            Taskbar.StartGuard();
            Taskbar.Hide();
        }
        else if (Taskbar.IsHidden)
        {
            Taskbar.Restore();
        }
    }

    /// <summary>
    /// Lets the real taskbar out for a moment, because the icons of background programs live there. The bar stays
    /// in sight and moves above it. The same button, or a little time, puts the taskbar away again.
    /// </summary>
    public void Peek()
    {
        if (!Settings.ReplaceTaskbar || _demo) return;
        if (Live.Peeking)
        {
            EndPeek();
            return;
        }
        ClosePanel();
        _peekUntil = DateTime.UtcNow.AddSeconds(12);
        Native.GetCursorPos(out _peekFrom);
        Live.Peeking = true;
        Taskbar.Peek();
        foreach (var bar in _bars) bar.Lift(Taskbar.HeightOn(bar.Screen));
    }

    private void EndPeek()
    {
        if (!Live.Peeking) return;
        Live.Peeking = false;
        if (Settings.ReplaceTaskbar) Taskbar.Hide();
        foreach (var bar in _bars) bar.Lift(0);
    }

    private void KeepTaskbarAway()
    {
        if (!Settings.ReplaceTaskbar || _demo) return;
        if (!Live.Peeking)
        {
            Taskbar.HideWindows();
            return;
        }
        // It stays while the pointer is on it or on one of its menus. A pointer still resting where the button
        // was clicked does not count: the taskbar has come up under it.
        Native.GetCursorPos(out var pointer);
        if (pointer != _peekFrom && Taskbar.IsUnderPointer())
        {
            var longer = DateTime.UtcNow.AddSeconds(4);
            if (longer > _peekUntil) _peekUntil = longer;
        }
        if (DateTime.UtcNow >= _peekUntil) EndPeek();
    }

    // ---- bars

    private void OnDisplayChanged(object? sender, EventArgs e) => _dispatcher.BeginInvoke(DispatcherPriority.Background, RebuildBars);
    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Desktop)
            _dispatcher.BeginInvoke(() => Theme.Apply(Settings));
    }

    public void RebuildBars()
    {
        if (_disposed) return;
        EndPeek();
        _bars.ForEach(b => b.Close());
        _bars.Clear();
        foreach (var screen in Desktop.Screens().Where(s => s.Primary || Settings.EveryScreen))
        {
            var bar = new BarWindow(this, screen);
            _bars.Add(bar);
            bar.Show();
        }
        AvoidFullScreen();
    }

    /// <summary>Where the islands are on this screen, so panels line up with what the user clicked.</summary>
    public Native.Rect IslandArea(Screen screen)
    {
        var area = BarWindow.Area(screen, Settings);
        if (_bars.Find(b => b.Screen.Handle == screen.Handle) is not { IslandWidth: > 0 and var width }) return area;
        var middle = (area.Left + area.Right) / 2;
        (area.Left, area.Right) = (middle - width / 2, middle + width / 2);
        return area;
    }

    private void AvoidFullScreen()
    {
        var covered = Desktop.FullScreen();
        foreach (var bar in _bars) bar.Visibility = covered != 0 && bar.Screen.Handle == covered ? Visibility.Hidden : Visibility.Visible;
    }

    // ---- apps

    private void LoadCatalog()
    {
        Task.Run(() => (Catalog: Apps.All(), Pins: Settings.Pins is null && !_demo ? Apps.TaskbarPins() : null)).ContinueWith(t =>
        {
            if (t.IsFaulted)
            {
                Log.Write("apps", t.Exception!.GetBaseException());
                return;
            }
            if (!_demo) Catalog = t.Result.Catalog;
            if (t.Result.Pins is { } pins)
            {
                Settings.Pins = pins;
                SaveSettings();
            }
            RefreshApps();
            CatalogChanged?.Invoke();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public void SetCatalog(IReadOnlyList<PinnedApp> apps) => Catalog = apps;

    public void RefreshApps()
    {
        if (_demo || _disposed) return;
        var windows = Desktop.Windows();
        NoteFront();
        var pins = Settings.Pins ?? [];

        string IdOf(OpenWindow w)
        {
            var pin = pins.Find(p => Same(p.Id, w.App) || Same(p.Id, w.Path));
            if (pin is not null) return pin.Id;
            return w.Path.Length == 0 || Catalog.Any(a => Same(a.Id, w.App)) ? w.App : w.Path;
        }

        var groups = windows.GroupBy(IdOf, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        // Pins in their order, then what was on the bar already, then what is new.
        var wanted = pins.Select(p => p.Id)
            .Concat(Live.Apps.Select(a => a.Id).Where(groups.ContainsKey))
            .Concat(groups.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        for (var i = 0; i < wanted.Count; i++)
        {
            var id = wanted[i];
            var open = groups.GetValueOrDefault(id) ?? [];
            var at = Live.Apps.ToList().FindIndex(a => Same(a.Id, id));
            if (at < 0) Live.Apps.Insert(i, new BarApp(id, NameOf(id, open.FirstOrDefault())) { Icon = Icons.Get(id) });
            else if (at != i) Live.Apps.Move(at, i);

            var app = Live.Apps[i];
            // Kept in the order they were opened, so a menu does not change under the pointer.
            open.Sort((a, b) => a.Handle.CompareTo(b.Handle));
            if (!app.Windows.SequenceEqual(open)) app.Windows = open;
            app.Pinned = pins.Exists(p => Same(p.Id, id));
            app.Active = open.Exists(w => w.Handle == _front && !Native.IsIconic(w.Handle));
        }
        while (Live.Apps.Count > wanted.Count) Live.Apps.RemoveAt(Live.Apps.Count - 1);
    }

    /// <summary>Ledge's own windows come and go in front. The app the user works with is still the same.</summary>
    private void NoteFront()
    {
        var front = Native.GetForegroundWindow();
        if (front == 0 || front == _front || Desktop.IsOurs(front)) return;
        _front = front;
        _recent.Remove(front);
        _recent.Insert(0, front);
        _recent.RemoveAll(w => !Native.IsWindow(w));
    }

    /// <summary>
    /// The windows in the order they were last used. How they lie on top of each other is only second best:
    /// a window that is always on top is not the one that was used last.
    /// </summary>
    private List<OpenWindow> RecentWindows()
    {
        NoteFront();
        return [.. Desktop.Windows().OrderBy(w => _recent.IndexOf(w.Handle) is var i && i < 0 ? int.MaxValue : i)];
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private string NameOf(string id, OpenWindow? window)
    {
        if (Settings.Pins?.Find(p => Same(p.Id, id)) is { } pin) return pin.Name;
        if (Catalog.FirstOrDefault(a => Same(a.Id, id)) is { } known) return known.Name;
        try
        {
            if (File.Exists(id) && System.Diagnostics.FileVersionInfo.GetVersionInfo(id).FileDescription is { Length: > 0 } description) return description;
        }
        catch (IOException) { }
        return window?.Title ?? Path.GetFileNameWithoutExtension(id);
    }

    public void Launch(string id, bool asAdministrator = false)
    {
        ClosePanel();
        if (_demo) return;
        Settings.Launches[id] = Settings.Launches.GetValueOrDefault(id) + 1;
        SaveSettings();
        Apps.Launch(id, asAdministrator);
    }

    /// <summary>What a click on an app does: start it, bring it to the front or put it away.</summary>
    public void Press(BarApp app)
    {
        if (!app.Running) Launch(app.Id);
        else if (app.Active) Desktop.Minimize(_front);
        else Desktop.Activate(app.Windows[0].Handle);
    }

    public void SetPinned(string id, string name, bool pinned)
    {
        Settings.Pins ??= [];
        Settings.Pins.RemoveAll(p => Same(p.Id, id));
        if (pinned) Settings.Pins.Add(new PinnedApp(id, name));
        SaveSettings();
        RefreshApps();
    }

    // ---- keyboard

    public void ApplyKeys()
    {
        _keys?.Dispose();
        var options = Settings.Keys;
        var wanted = !_demo && options != new KeyOptions(false, false, false, false);
        _keys = wanted ? new KeyboardHook(options, (action, index) => _dispatcher.BeginInvoke(DispatcherPriority.Send, () => Act(action, index))) : null;
    }

    private void Act(ShellAction action, int index)
    {
        switch (action)
        {
            case ShellAction.ToggleStart: Toggle(PanelKind.Start); break;
            case ShellAction.ToggleClipboard: Toggle(PanelKind.Clipboard); break;
            case ShellAction.ToggleQuick: Toggle(PanelKind.Quick); break;
            case ShellAction.LaunchApp when index < Live.Apps.Count: Press(Live.Apps[index]); break;
            case ShellAction.SwitchOpen:
                ClosePanel();
                _switcher = new Switcher(RecentWindows(), index);
                break;
            case ShellAction.SwitchNext: _switcher?.Move(1); break;
            case ShellAction.SwitchPrevious: _switcher?.Move(-1); break;
            case ShellAction.SwitchClose: _switcher?.CloseSelected(); break;
            case ShellAction.SwitchCancel: _switcher?.Cancel(); _switcher = null; break;
            case ShellAction.SwitchCommit: _ = CommitSwitchAsync(); break;
        }
    }

    /// <summary>
    /// The hook hears of the release of Alt before Windows has dealt with it. A window that came forward in
    /// between would take the first letters for shortcuts, because Alt would still be down.
    /// </summary>
    private async Task CommitSwitchAsync()
    {
        const int alt = 0x12;
        var switcher = _switcher;
        _switcher = null;
        for (var i = 0; i < 20 && Native.GetAsyncKeyState(alt) < 0; i++) await Task.Delay(5);
        await Task.Delay(10);
        switcher?.Commit();
    }

    public void PreviewSwitcher() => _switcher = new Switcher(_demo ? Demo.Windows : RecentWindows(), 1);

    // ---- panels

    /// <param name="above">Where on the screen the panel belongs, if not at its usual place.</param>
    public void Toggle(PanelKind kind, Screen? screen = null, int? above = null)
    {
        EndPeek();
        PanelMiddle = above;
        // A click on the bar takes the focus from the panel, which closes it. The same click must not open it again.
        var justClosed = _panel is null && _panelKind == kind && (DateTime.UtcNow - _panelClosed).TotalMilliseconds < 200;
        var wasOpen = _panel is not null && _panelKind == kind;
        ClosePanel();
        if (justClosed || wasOpen) return;

        screen ??= Desktop.ScreenUnderPointer();
        NoteFront();
        if (kind == PanelKind.Clipboard) Paste.Remember(_front);
        Window panel = kind switch
        {
            PanelKind.Start => new StartPanel(this, screen),
            PanelKind.Home => new HomePanel(this, screen),
            PanelKind.Media => new MediaPanel(this, screen),
            PanelKind.Clipboard => new ClipboardPanel(this, screen),
            PanelKind.Quick => new QuickPanel(this, screen),
            PanelKind.About => new AboutWindow(),
            _ => new SettingsWindow(this),
        };
        _panel = panel;
        _panelKind = kind;
        panel.Closed += (_, _) =>
        {
            GiveBackFocus();
            if (_panel != panel) return;
            _panel = null;
            _panelClosed = DateTime.UtcNow;
        };
        panel.Show();
        var handle = new System.Windows.Interop.WindowInteropHelper(panel).Handle;
        Desktop.BringForward(handle);
        panel.Activate();
        // Coming forward by the longer way can leave a window in front that gets no keys.
        if (Native.GetFocus() != handle) Native.SetFocus(handle);
    }

    /// <summary>When a panel goes, the keyboard belongs to the app the user came from, not to the bar.</summary>
    public void GiveBackFocus()
    {
        if (_disposed || (_panel is not null && _panel.IsActive)) return;
        var front = Native.GetForegroundWindow();
        if ((front == 0 || Desktop.IsOurs(front)) && _front != 0 && Native.IsWindow(_front) && !Native.IsIconic(_front)) Desktop.BringForward(_front);
    }

    public void ClosePanel()
    {
        var panel = _panel;
        _panel = null;
        panel?.Close();
    }

    // ---- things the user does

    public void StartTimer(TimeSpan length, string label)
    {
        Agenda.Timer = Countdown.Start(length, label, DateTimeOffset.Now);
        SaveAgenda();
    }

    /// <summary>A player that Windows does not know may still show its song in the title of its window.</summary>
    private void ShowMedia(NowPlaying? now)
    {
        if (_demo) return;
        if (now is not null)
        {
            _guess = null;
            _media.Other = null;
            Live.Media = AsWished(now);
            return;
        }
        if (_guessing) return;
        _guessing = true;
        var windows = RecentWindows();
        var last = _guess;
        Task.Run(() =>
        {
            var songs = windows.Select(w => (Window: w, Track: Players.FromWindow(w.Title, w.Path))).Where(w => w.Track is not null).ToList();
            var sounding = Audio.Sounding();
            if (songs.Count > 0)
            {
                var (window, track) = songs.OrderByDescending(s => sounding.Contains(s.Window.Path)).First();
                return Guessed(window, new NowPlaying(track!.Title, track.Artist, false, TimeSpan.Zero, TimeSpan.Zero, null, default), sounding);
            }
            // A paused Spotify and a tab in the background no longer name the song. It is still the one to go on with.
            return last is { } kept && windows.Exists(w => w.Handle == kept.Window.Handle) ? Guessed(kept.Window, kept.Song, sounding) : null;
        }).ContinueWith(t =>
        {
            _guessing = false;
            if (t.IsFaulted)
            {
                Log.Write("media by title", t.Exception!.GetBaseException());
                return;
            }
            _guess = t.Result;
            _media.Other = _guess?.Player;
            Live.Media = _guess is { } guess ? AsWished(guess.Song) : null;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>What the player itself says goes before what can be heard.</summary>
    private Guess Guessed(OpenWindow window, NowPlaying song, HashSet<string> sounding)
    {
        var player = _windowPlayers.For(window, song.Title);
        var said = player?.Playing;
        return new Guess(window, song with { Playing = said ?? sounding.Contains(window.Path), CanNext = player?.CanNext ?? true, CanPrevious = player?.CanPrevious ?? true }, player, said is not null);
    }

    /// <param name="Sure">Whether the player says itself if it plays.</param>
    private sealed record Guess(OpenWindow Window, NowPlaying Song, IWindowPlayer? Player, bool Sure);

    /// <summary>For the report in the player: which program shows the song, and how it can be reached. No titles.</summary>
    public string PlayerFound => _guess is { } guess ? $"{Path.GetFileName(guess.Window.Path)}, {guess.Player?.Kind ?? "no button found yet"}" : "not needed";

    private NowPlaying AsWished(NowPlaying now)
    {
        var playing = _wish.Show(now.Playing, DateTimeOffset.Now);
        // The place in the song belongs to the state the player reported, so it stands still until they agree.
        return playing == now.Playing ? now : now with { Playing = playing, Position = now.PositionAt(DateTimeOffset.Now), At = DateTimeOffset.Now };
    }

    public int? PanelMiddle { get; private set; }

    public Task PlayPauseAsync() => SetPlayingAsync(Live.Media is not { Playing: true });

    public async Task SetPlayingAsync(bool playing)
    {
        // Shown at once. Some players take a second to say so themselves, and the sound of one that says nothing fades late.
        _wish.Make(playing, DateTimeOffset.Now, TimeSpan.FromSeconds(_guess is null or { Sure: true } ? 4 : 15));
        if (Live.Media is { } media) Live.Media = media with { Playing = playing, Position = media.PositionAt(DateTimeOffset.Now), At = DateTimeOffset.Now };
        if (!_demo) await _media.SetPlayingAsync(playing);
    }

    /// <param name="percent">Null leaves it as it is.</param>
    public void SetVolume(int? percent, bool muted)
    {
        if (Live.Volume is not { } now) return;
        var level = percent is { } wanted ? wanted / 100f : now.Level;
        Live.Volume = (level, muted);
        if (!_demo) Task.Run(() => { Audio.Set(level); Audio.SetMuted(muted); });
    }

    public void SaveSettings()
    {
        if (!_demo) TrySave(() => _settingsFile.Save(Settings));
    }

    public void SaveAgenda()
    {
        if (!_demo) TrySave(() => _agendaFile.Save(Agenda));
        Live.RaiseNow();
    }

    private static void TrySave(Action save)
    {
        try { save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("save", e); }
    }

    private void ShowTrayMenu()
    {
        var menu = new BarMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        menu.FillMain(this);
        if (_bars.Count > 0) BarMenu.Prepare(_bars[0]);
        menu.IsOpen = true;
    }

    public void Restart()
    {
        // The new copy waits until this one has gone and the taskbar is back.
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--wait") { UseShellExecute = false })?.Dispose();
        Application.Current.Shutdown();
    }

    public bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Ledge") is not null;
        }
        set => SetAutostart(value);
    }

    public static void SetAutostart(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue("Ledge", $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue("Ledge", false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // First of all, in case anything below fails.
        if (Taskbar.IsHidden && !_demo) Taskbar.Restore();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _second.Stop();
        _windowsChanged.Stop();
        Ai.Dispose();
        _tray?.Dispose();
        _keys?.Dispose();
        _watcher?.Dispose();
        _bars.ForEach(b => b.Close());
        Clipboard.Dispose();
        _meter.Dispose();
    }
}
