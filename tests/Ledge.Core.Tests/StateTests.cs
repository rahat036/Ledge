using System.Text;
using Ledge.Core;

namespace Ledge.Core.Tests;

public class KeyRulesTests
{
    private const int Win = 0x5B, Alt = 0xA4, Tab = 0x09, Escape = 0x1B, Right = 0x27;
    private static KeyRules All() => new() { Options = new(true, true, true, true) };

    [Fact]
    public void Nothing_is_touched_when_everything_is_off()
    {
        var rules = new KeyRules();
        for (var key = 1; key < 255; key++)
            foreach (var held in new[] { Mods.None, Mods.Win, Mods.Alt, Mods.Alt | Mods.Shift, Mods.Win | Mods.Ctrl })
            {
                Assert.Equal(default, rules.Next(key, true, held));
                Assert.Equal(default, rules.Next(key, false, held));
            }
    }

    [Fact]
    public void Ordinary_typing_always_passes()
    {
        var rules = All();
        for (var key = 'A'; key <= 'Z'; key++)
        {
            Assert.Equal(default, rules.Next(key, true, Mods.None));
            Assert.Equal(default, rules.Next(key, false, Mods.None));
            Assert.Equal(default, rules.Next(key, true, Mods.Ctrl));
        }
    }

    [Fact]
    public void Win_alone_opens_start()
    {
        var rules = All();
        Assert.Equal(default, rules.Next(Win, true, Mods.None));
        Assert.Equal(default, rules.Next(Win, true, Mods.Win));
        Assert.Equal(new KeyDecision(true, ShellAction.ToggleStart, Mask.KeyThenWinUp), rules.Next(Win, false, Mods.None));
    }

    [Fact]
    public void Win_with_another_key_stays_with_windows()
    {
        var rules = All();
        rules.Next(Win, true, Mods.None);
        Assert.Equal(default, rules.Next('E', true, Mods.Win));
        Assert.Equal(default, rules.Next('E', false, Mods.Win));
        Assert.Equal(default, rules.Next(Win, false, Mods.None));
    }

    [Fact]
    public void Win_V_is_swallowed_together_with_its_release()
    {
        var rules = All();
        rules.Next(Win, true, Mods.None);
        Assert.Equal(new KeyDecision(true, ShellAction.ToggleClipboard, Mask.Key), rules.Next('V', true, Mods.Win));
        Assert.True(rules.Next('V', false, Mods.Win).Swallow);
        Assert.Equal(default, rules.Next(Win, false, Mods.None));
    }

    [Fact]
    public void Win_with_more_modifiers_stays_with_windows()
        => Assert.Equal(default, All().Next('V', true, Mods.Win | Mods.Ctrl));

    [Fact]
    public void Win_and_a_number_launches_that_app()
        => Assert.Equal(new KeyDecision(true, ShellAction.LaunchApp, Mask.Key, 2), All().Next('3', true, Mods.Win));

    [Fact]
    public void A_release_lost_on_the_lock_screen_leaves_nothing_stuck()
    {
        var rules = All();
        rules.Next(Win, true, Mods.None);
        rules.Next('L', true, Mods.Win);
        // Both releases go to the lock screen. Afterwards V is just V.
        Assert.Equal(default, rules.Next('V', true, Mods.None));
    }

    [Fact]
    public void Alt_tab_opens_moves_and_commits()
    {
        var rules = All();
        rules.Next(Alt, true, Mods.None);
        Assert.Equal(new KeyDecision(true, ShellAction.SwitchOpen, Mask.Key, 1), rules.Next(Tab, true, Mods.Alt));
        Assert.Equal(ShellAction.SwitchNext, rules.Next(Tab, true, Mods.Alt).Action);
        Assert.Equal(ShellAction.SwitchPrevious, rules.Next(Tab, true, Mods.Alt | Mods.Shift).Action);
        Assert.Equal(ShellAction.SwitchNext, rules.Next(Right, true, Mods.Alt).Action);
        Assert.Equal(new KeyDecision(false, ShellAction.SwitchCommit), rules.Next(Alt, false, Mods.None));
        Assert.False(rules.Switching);
        Assert.True(rules.Next(Tab, false, Mods.None).Swallow);
        Assert.Equal(default, rules.Next(Tab, true, Mods.None));
    }

    [Fact]
    public void Escape_leaves_the_switcher()
    {
        var rules = All();
        rules.Next(Tab, true, Mods.Alt);
        Assert.Equal(ShellAction.SwitchCancel, rules.Next(Escape, true, Mods.Alt).Action);
        Assert.Equal(default, rules.Next(Alt, false, Mods.None));
    }

    [Fact]
    public void A_lost_alt_release_ends_switching()
    {
        var rules = All();
        rules.Next(Tab, true, Mods.Alt);
        Assert.Equal(new KeyDecision(false, ShellAction.SwitchCancel), rules.Next('X', true, Mods.None));
        Assert.Equal(default, rules.Next('Y', true, Mods.None));
    }
}

public class ClipboardHistoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Copying_again_moves_up_and_keeps_the_pin()
    {
        var history = new ClipboardHistory();
        history.AddText("one", Now);
        history.Clips[0].Pinned = true;
        history.AddText("two", Now);
        history.AddText("one", Now);
        Assert.Equal(["one", "two"], history.Clips.Select(c => c.Text));
        Assert.True(history.Clips[0].Pinned);
    }

    [Fact]
    public void Old_entries_go_but_pins_stay()
    {
        var history = new ClipboardHistory { MostEntries = 3, MostImages = 1 };
        history.AddText("keep", Now);
        history.Clips[0].Pinned = true;
        history.AddImage("aaa", "1 × 1", Now);
        Assert.Equal(["aaa"], history.AddImage("bbb", "1 × 1", Now));
        for (var i = 0; i < 5; i++) history.AddText($"text {i}", Now);
        Assert.Equal(["text 4", "text 3", "text 2", "keep"], history.Clips.Select(c => c.Text));
        Assert.Equal("keep", history.Find("").First().Text);
    }

    [Theory]
    [InlineData("#ff8800", ClipKind.Color)]
    [InlineData("https://example.com/x", ClipKind.Link)]
    [InlineData("example.com", ClipKind.Text)]
    [InlineData("# heading", ClipKind.Text)]
    public void Kinds(string text, ClipKind kind) => Assert.Equal(kind, ClipboardHistory.KindOf(text));

    [Fact]
    public void Blank_and_huge_texts_are_ignored()
    {
        var history = new ClipboardHistory();
        history.AddText("  \n", Now);
        history.AddText(new string('x', ClipboardHistory.LongestText + 1), Now);
        Assert.Empty(history.Clips);
    }

    [Fact]
    public void Search_needs_every_word()
    {
        var history = new ClipboardHistory();
        history.AddText("Invoice for March", Now);
        history.AddText("March meeting", Now);
        history.AddText("https://example.com/march", Now);
        Assert.Single(history.Find("march INVOICE"));
        Assert.Single(history.Find("", ClipKind.Link));
    }

    [Fact]
    public void Clearing_returns_the_pictures_to_delete()
    {
        var history = new ClipboardHistory();
        history.AddImage("aaa", "1 × 1", Now);
        history.AddImage("bbb", "2 × 2", Now);
        history.Clips[0].Pinned = true;
        Assert.Equal(["aaa"], history.Clear());
        Assert.Equal("bbb", Assert.Single(history.Clips).Image);
    }
}

public class StorageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ledge-" + Guid.NewGuid());
    private string File_ => Path.Combine(_folder, "sub", "data.json");
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private sealed class Flip : IProtector
    {
        public byte[] Protect(byte[] data) => [.. data.Select(b => (byte)~b)];
        public byte[] Unprotect(byte[] data) => Protect(data);
    }

    [Fact]
    public void Settings_survive_a_round_trip()
    {
        var file = new JsonFile<Settings>(File_);
        Assert.False(file.Load().ReplaceTaskbar);
        Assert.True(file.Load().Glass);
        file.Save(new Settings { ReplaceTaskbar = true, Edge = BarEdge.Top, Place = new("Vienna", 48.2, 16.37), Pins = [new("a", "A")] });
        var loaded = file.Load();
        Assert.True(loaded.ReplaceTaskbar);
        Assert.Equal(BarEdge.Top, loaded.Edge);
        Assert.Equal(new Place("Vienna", 48.2, 16.37), loaded.Place);
        Assert.Equal(new PinnedApp("a", "A"), Assert.Single(loaded.Pins!));
    }

    [Fact]
    public void Protected_files_do_not_hold_plain_text()
    {
        var file = new JsonFile<ClipboardHistory>(File_, new Flip());
        var history = new ClipboardHistory();
        history.AddText("secret phrase", DateTimeOffset.UnixEpoch);
        file.Save(history);
        Assert.DoesNotContain("secret phrase", Encoding.UTF8.GetString(File.ReadAllBytes(File_)));
        Assert.Equal("secret phrase", file.Load().Clips[0].Text);
    }

    [Fact]
    public void A_damaged_file_is_set_aside()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, "{ not json");
        Assert.NotNull(new JsonFile<Settings>(File_).Load());
        Assert.Equal("{ not json", File.ReadAllText(File_ + ".bad"));
    }

    [Fact]
    public void Shortcuts_and_the_taskbar_are_untouched_by_default()
    {
        var settings = new Settings();
        Assert.False(settings.ReplaceTaskbar);
        Assert.Equal(new KeyOptions(false, false, false, false), settings.Keys);
    }
}

public class AgendaTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0);

    [Fact]
    public void Lines_become_todos_or_events()
    {
        var agenda = new Agenda();
        Assert.Null(agenda.Add("Buy milk", Now));
        agenda.Add("Later at 18:00", Now);
        agenda.Add("Sooner at 14:00", Now);
        Assert.Equal("Buy milk", Assert.Single(agenda.Todos).Text);
        Assert.Equal(["Sooner", "Later"], agenda.On(Now).Select(e => e.Title));
        Assert.Equal("Sooner", agenda.NextToday(Now)!.Title);
    }

    [Fact]
    public void Reminders_come_once()
    {
        var agenda = new Agenda();
        agenda.Add("Call at 12:09", Now);
        Assert.Empty(agenda.TakeReminders(Now.AddMinutes(-5)));
        Assert.Single(agenda.TakeReminders(Now));
        Assert.Empty(agenda.TakeReminders(Now.AddMinutes(1)));
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, "2026-11-30")]
    [InlineData(DayOfWeek.Sunday, "2026-11-29")]
    public void Month_pages_start_on_the_right_day(DayOfWeek first, string start)
    {
        var days = MonthGrid.Days(Now, first);
        Assert.Equal(42, days.Length);
        Assert.Equal(DateTime.Parse(start), days[0]);
    }
}

public class WeatherTests
{
    private const string Report = """
        {"current":{"time":"2026-12-26T12:15","temperature_2m":-1.4,"apparent_temperature":-5.2,"relative_humidity_2m":81,"wind_speed_10m":9.7,"weather_code":73,"is_day":1},
         "hourly":{"time":["2026-12-26T12:00","2026-12-26T13:00","2026-12-26T14:00"],"temperature_2m":[-1.4,-1.1,-0.8],"weather_code":[73,71,3],"precipitation_probability":[90,null,20]},
         "daily":{"time":["2026-12-26","2026-12-27"],"weather_code":[73,0],"temperature_2m_max":[0.2,3.1],"temperature_2m_min":[-6.3,-7.0]}}
        """;

    [Fact]
    public void A_report_is_read()
    {
        var report = WeatherClient.ParseReport(Report, "Vienna");
        Assert.Equal(("Vienna", -1.4, Sky.Snow, "Snow", true), (report.Place, report.Temperature, report.Sky, report.Description, report.IsDay));
        Assert.Equal([13, 14], report.Hours.Select(h => h.Time.Hour));
        Assert.Equal(0, report.Hours[0].RainChance);
        Assert.Equal(new DayForecast(new(2026, 12, 27), 3.1, -7.0, Sky.Clear), report.Days[1]);
    }

    [Fact]
    public void Places_are_read()
    {
        Assert.Empty(WeatherClient.ParsePlaces("""{"generationtime_ms":0.5}"""));
        var place = Assert.Single(WeatherClient.ParsePlaces("""{"results":[{"name":"Vienna","admin1":"Vienna","country":"Austria","latitude":48.2,"longitude":16.37}]}"""));
        Assert.Equal(new Place("Vienna, Austria", 48.2, 16.37), place);
    }
}

public class TransparencyTests
{
    [Fact]
    public void Each_kind_is_told_apart()
    {
        Assert.Equal(Alpha.None, Transparency.Of([10, 20, 30, 0, 200, 200, 200, 0]));
        // Half transparent white: 128 when multiplied, 255 when not.
        Assert.Equal(Alpha.Premultiplied, Transparency.Of([128, 128, 128, 128, 0, 0, 0, 0]));
        Assert.Equal(Alpha.Straight, Transparency.Of([255, 255, 255, 128, 0, 0, 0, 0]));
        Assert.Equal(Alpha.Premultiplied, Transparency.Of([255, 0, 9, 255]));
        Assert.Equal(Alpha.None, Transparency.Of([]));
    }
}

public class PlayersTests
{
    private static PlayerState P(string id, bool playing, bool current = false, string title = "song") => new(id, title, playing, current);

    [Fact]
    public void The_one_that_plays_is_shown()
    {
        Assert.Equal(1, Players.Pick([P("spotify", false, true), P("browser", true)], "spotify"));
        Assert.Equal(1, Players.Pick([P("spotify", true), P("browser", true, true)], "spotify"));
        Assert.Equal(0, Players.Pick([P("spotify", false), P("browser", false, true)], "spotify"));
        Assert.Equal(1, Players.Pick([P("spotify", false), P("browser", false, true)], null));
    }

    [Fact]
    public void A_player_without_a_title_is_not_shown()
    {
        Assert.Equal(-1, Players.Pick([], null));
        Assert.Equal(-1, Players.Pick([P("a", true, true, " ")], "a"));
        Assert.Equal(1, Players.Pick([P("a", true, true, ""), P("b", false)], null));
    }

    [Theory]
    [InlineData("Some Artist - Some Song", @"C:\Apps\Spotify.exe", "Some Song", "Some Artist")]
    [InlineData("Artist - Song - Live", "Spotify.exe", "Song - Live", "Artist")]
    [InlineData("(3) A video - part 2 - YouTube - Google Chrome", @"C:\x\chrome.exe", "A video - part 2", "YouTube")]
    [InlineData("A video - YouTube and 4 more pages - Personal - Microsoft Edge", "msedge.exe", "A video", "YouTube")]
    [InlineData("A song - YouTube Music", "msedge.exe", "A song", "YouTube Music")]
    public void Songs_in_window_titles(string title, string program, string song, string artist)
        => Assert.Equal(new Track(song, artist), Players.FromWindow(title, program));

    [Theory]
    [InlineData("Spotify Premium", "Spotify.exe")]
    [InlineData("YouTube - Google Chrome", "chrome.exe")]
    [InlineData("Artist - Song.mp3", "notepad.exe")]
    [InlineData("", "")]
    public void Other_titles_are_not_songs(string title, string program) => Assert.Null(Players.FromWindow(title, program));
}

public class PlaybackTests
{
    private sealed class Fake(bool playing) : IPlayer
    {
        public bool TakesSet = true, TakesToggle = true, FollowsSet = true, FollowsToggle = true;
        public int Slow, Sets, Toggles, Keys;
        private bool _state = playing;
        private bool? _next;

        public bool? Playing => _state;

        public Task<bool> SetAsync(bool wanted)
        {
            Sets++;
            if (TakesSet && FollowsSet) _next = wanted;
            return Task.FromResult(TakesSet);
        }

        public Task<bool> ToggleAsync()
        {
            Toggles++;
            if (TakesToggle && FollowsToggle) _next = !_state;
            return Task.FromResult(TakesToggle);
        }

        public Task Wait(TimeSpan time)
        {
            if (_next is { } next && Slow-- <= 0) (_state, _next) = (next, null);
            return Task.CompletedTask;
        }

        public Task<string> Ask(bool wanted, bool outdated = false) => Playback.SetPlayingAsync(this, wanted, () => Keys++, () => outdated, Wait);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_slow_player_is_asked_only_once(bool wanted)
    {
        var player = new Fake(!wanted) { Slow = 8 };
        Assert.Equal("followed", await player.Ask(wanted));
        Assert.Equal((wanted, 1, 0, 0), (player.Playing, player.Sets, player.Toggles, player.Keys));
    }

    [Fact]
    public async Task What_is_so_already_is_left_alone()
    {
        var player = new Fake(true);
        await player.Ask(true);
        Assert.Equal((0, 0, 0), (player.Sets, player.Toggles, player.Keys));
    }

    [Fact]
    public async Task The_toggle_and_the_key_are_for_players_that_refuse()
    {
        var toggles = new Fake(true) { TakesSet = false };
        await toggles.Ask(false);
        Assert.Equal((false, 1, 0), (toggles.Playing, toggles.Toggles, toggles.Keys));

        var deaf = new Fake(true) { TakesSet = false, TakesToggle = false };
        await deaf.Ask(false);
        Assert.Equal(1, deaf.Keys);

        var pretends = new Fake(true) { FollowsSet = false };
        Assert.Equal("followed the toggle", await pretends.Ask(false));
        Assert.Equal((false, 0), (pretends.Playing, pretends.Keys));
    }

    [Fact]
    public async Task A_newer_press_ends_the_older_one()
    {
        var player = new Fake(true) { TakesSet = false };
        await player.Ask(false, outdated: true);
        Assert.Equal((0, 0), (player.Toggles, player.Keys));
    }

    [Fact]
    public void The_button_does_not_jump_back()
    {
        var now = DateTimeOffset.UnixEpoch.AddYears(50);
        var wish = new PlayWish();
        Assert.True(wish.Show(true, now));
        wish.Make(false, now, TimeSpan.FromSeconds(4));
        Assert.False(wish.Show(true, now.AddSeconds(1)));
        Assert.False(wish.Show(false, now.AddSeconds(2)));
        // From then on the player is believed, for example when it is started somewhere else.
        Assert.True(wish.Show(true, now.AddSeconds(3)));
        wish.Make(false, now, TimeSpan.FromSeconds(4));
        Assert.True(wish.Show(true, now.AddSeconds(5)));
    }
}

public class PageButtonTests
{
    [Theory]
    [InlineData("Pause keyboard shortcut k", "k", true, true)]
    [InlineData("Play (k)", "", true, false)]
    [InlineData("Wiedergabe (k)", "", true, false)]
    [InlineData("Wiedergabe pausieren (k)", "", true, true)]
    [InlineData("Pause Tastenkombination k", "", true, true)]
    [InlineData("বিরতি (k)", "", true, true)]
    [InlineData("???", "k", true, null)]
    [InlineData("Play all", "", false, false)]
    [InlineData("Search with your voice", "", false, null)]
    [InlineData("Next keyboard shortcut SHIFT+n", "SHIFT+n", false, null)]
    [InlineData("Special K", "", false, null)]
    public void The_play_button_is_known_by_its_shortcut(string label, string shortcut, bool isPlay, bool? playing)
    {
        Assert.Equal(isPlay, Players.IsPlayButton(label, shortcut));
        Assert.Equal(playing, Players.ButtonMeansPlaying(label));
    }
}

public class AskingTests
{
    // A Saturday.
    private static readonly DateTime Now = new(2026, 12, 26, 17, 30, 0);

    [Theory]
    [InlineData("remind me to call Anna tomorrow at 3", "event: Call Anna @ tomorrow at 3", "Call Anna", "2026-12-27 15:00")]
    [InlineData("send the invoice on Friday at 10", "event: Invoice @ Friday at 10:00", "Invoice", "2027-01-01 10:00")]
    [InlineData("Erinnere mich am Dienstag um 16 Uhr an den Elternabend", "event: Elternabend @ Tuesday at 16:00", "Elternabend", "2026-12-29 16:00")]
    [InlineData("Morgen um 5 Uhr Abfahrt", "event: Abfahrt @ tomorrow at 5:00", "Abfahrt", "2026-12-27 05:00")]
    [InlineData("dentist appointment 12 January 8am", "event: Dentist @ 12 Jan @ 8:00 AM", "Dentist", "2027-01-12 08:00")]
    [InlineData("lunch tomorrow at one", "event: Lunch @ tomorrow at 1", "Lunch", "2026-12-27 13:00")]
    [InlineData("lunch with Sara next Wednesday at noon", "event: Lunch with Sara @ next Wednesday at noon", "Lunch with Sara", "2026-12-30 12:00")]
    public void Appointments(string said, string reply, string title, string start)
    {
        var entry = Assert.IsType<Wish.Event>(Asking.Read(reply, said, Now)).Entry;
        Assert.Equal((title, start), (entry.Title, entry.Start!.Value.ToString("yyyy-MM-dd HH:mm")));
    }

    [Theory]
    [InlineData("don't let me forget the water bill", "event: Water bill @ tomorrow at 4:00")]
    [InlineData("Müll rausbringen nicht vergessen", "event: Müll rausbringen @ not now")]
    [InlineData("see Tom at 9", "event: See Tom @ tomorrow at 17:45")]
    public void Invented_times_do_not_become_appointments(string said, string reply) => Assert.IsType<Wish.Todo>(Asking.Read(reply, said, Now));

    [Fact]
    public void Everything_else()
    {
        Wish? Read(string reply, string said = "x") => Asking.Read(reply, said, Now);
        Assert.Equal(new Wish.Media(MediaAct.Previous), Read("media: previous; media: play"));
        Assert.Equal(new Wish.Open("Outlook"), Read("open: Outlook; media: play; todo: Write email"));
        Assert.Equal(new Wish.Volume(25, 0, null), Read("volume: 25%", "volume to 25"));
        Assert.Null(Read("volume: 90", "a bit louder"));
        Assert.Equal(new Wish.Brightness(null, -20), Read("brightness: down"));
        Assert.Equal(new Wish.Timer(TimeSpan.FromMinutes(90), "Wake up"), Read("timer: 1.5 h @ Wake up"));
        Assert.Equal(new Wish.Say("Canberra."), Read("answer: Canberra."));
        Assert.Equal(new Wish.Web("thanks in Italian"), Read("Grà-Ciao", "thanks in Italian"));
        Assert.Equal(new Wish.Timer(TimeSpan.FromMinutes(20), "Wäsche"), Read("todo: Timer 20 min @ Wäsche"));
        Assert.Equal(new Wish.Open("Excel"), Read("todo: starte Excel"));
        Assert.Null(Read("timer: 1440 min @ A Day"));
        Assert.Equal(new Wish.Weather(""), Read("weather: here"));
        Assert.Equal(new Wish.Todo("Buy a present"), Read("command: todo: Buy a present"));
        Assert.Equal(new Wish.Open("outlook"), Read("command: start outlook; todo: Write email"));
        Assert.IsType<Wish.Web>(Read("command: write to the landlord"));
        Assert.Null(Read("shutdown: now"));
        Assert.Null(Read("delete: C:\\"));
        Assert.IsType<Wish.Web>(Read(""));
    }

    [Theory]
    [InlineData("<think>\n\n</think>\n\nHello", "Hello")]
    [InlineData("<thi", "")]
    [InlineData("<think>so", "")]
    [InlineData("\nHello <b>", "Hello <b>")]
    public void Thoughts_are_not_shown(string said, string shown) => Assert.Equal(shown, Asking.WithoutThoughts(said));

    [Fact]
    public void New_numbers_are_noticed()
    {
        Assert.Empty(Asking.NewNumbers("am 31. März 2027, 1.200 Euro", "March 31, 2027, €1,200"));
        // The year belongs to the first date only.
        Assert.Equal(["2027"], Asking.NewNumbers("bis 31. März 2027, Antwort bis 31. Dezember", "until March 31, 2027, reply by December 31, 2027"));
        Assert.Equal(["1,300"], Asking.NewNumbers("1.200 Euro bis 5.", "€1,300 until 5"));
    }
}

public class PackageFilesTests
{
    private sealed class Server(byte[] file) : HttpMessageHandler
    {
        public long Sent;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var range = request.Headers.Range!.Ranges.Single();
            var (from, to) = ((int)range.From!, Math.Min((int)range.To!, file.Length - 1));
            Sent += to - from + 1;
            var content = new ByteArrayContent(file, from, to - from + 1);
            content.Headers.ContentRange = new System.Net.Http.Headers.ContentRangeHeaderValue(from, to, file.Length);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.PartialContent) { Content = content });
        }
    }

    [Fact]
    public async Task Only_what_is_needed_and_only_what_is_right()
    {
        var wanted = new byte[300_000];
        new Random(1).NextBytes(wanted);
        var other = new byte[8_000_000];
        new Random(2).NextBytes(other);
        using var packed = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(packed, System.IO.Compression.ZipArchiveMode.Create, true))
            foreach (var (name, bytes) in new[] { ("linux/big.so", other), ("win/a.dll", wanted), ("mac/big.dylib", other) })
                using (var entry = zip.CreateEntry(name).Open()) entry.Write(bytes);
        var server = new Server(packed.ToArray());
        using var http = new HttpClient(server);
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var file = new PackageFile("p", "1", "win/a.dll", wanted.Length, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(wanted)));
            var last = 0.0;
            await PackageFiles.FetchAsync(http, [file], folder, p => last = p, default);
            Assert.Equal(1, last);
            Assert.Equal(wanted, File.ReadAllBytes(Path.Combine(folder, "a.dll")));
            Assert.True(server.Sent < 4_000_000);

            var changed = file with { Sha256 = new string('0', 64) };
            File.Delete(Path.Combine(folder, "a.dll"));
            await Assert.ThrowsAsync<InvalidDataException>(() => PackageFiles.FetchAsync(http, [changed], folder, _ => { }, default));
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally { Directory.Delete(folder, true); }
    }
}

public class DamagedFileTests
{
    [Theory]
    [InlineData("{\"Launches\":null,\"Welcomed\":true}")]
    [InlineData("null")]
    [InlineData("{\"Edge\":\"Sideways\"}")]
    [InlineData("not json")]
    public void Settings_that_make_no_sense_are_started_afresh(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            File.WriteAllText(path, text);
            var settings = new JsonFile<Settings>(path).Load();
            Assert.NotNull(settings.Launches);
            Assert.NotNull(settings.SearchEngine);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bad");
        }
    }
}
