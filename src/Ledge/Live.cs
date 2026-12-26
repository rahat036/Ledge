using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge;

internal abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }

    protected void Raise(params ReadOnlySpan<string> names)
    {
        foreach (var name in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>An app on the bar: pinned, running or both.</summary>
internal sealed class BarApp(string id, string name) : Observable
{
    private IReadOnlyList<OpenWindow> _windows = [];
    private bool _active, _pinned;

    public string Id { get; } = id;
    public string Name { get; } = name;
    public ImageSource? Icon { get; init; }
    public string Initial => Name.Length > 0 ? Name[..1].ToUpper(CultureInfo.CurrentCulture) : "?";

    public IReadOnlyList<OpenWindow> Windows
    {
        get => _windows;
        set { if (Set(ref _windows, value)) Raise(nameof(Running), nameof(Several), nameof(Tip)); }
    }
    public bool Active { get => _active; set => Set(ref _active, value); }
    public bool Pinned { get => _pinned; set => Set(ref _pinned, value); }
    public bool Running => _windows.Count > 0;
    public bool Several => _windows.Count > 1;
    public string Tip => _windows.Count == 1 ? _windows[0].Title : _windows.Count > 1 ? $"{Name} ({_windows.Count} windows)" : Name;
}

internal sealed record Notice(string Icon, string Title, string Detail, DateTimeOffset Until);

/// <summary>Everything the bar and the panels show. It is changed on the interface thread only.</summary>
internal sealed class Live(Settings settings, Agenda agenda) : Observable
{
    private WeatherReport? _weather;
    private Load? _load;
    private NowPlaying? _media;
    private Notice? _notice;
    private (float Level, bool Muted)? _volume;
    private (int Percent, bool Charging)? _battery;
    private string _time = "", _date = "";

    public ObservableCollection<BarApp> Apps { get; } = [];

    // ---- clock

    public string Time { get => _time; private set => Set(ref _time, value); }
    public string Greeting => DateTime.Now.Hour switch { < 5 => "Good night", < 12 => "Good morning", < 18 => "Good afternoon", _ => "Good evening" } + ", " + UserName;
    public string LongDate => DateTime.Now.ToString("D", CultureInfo.CurrentCulture);
    public string UserName { get; set; } = Environment.UserName;
    public string UserInitial => UserName.Length > 0 ? UserName[..1].ToUpper(CultureInfo.CurrentCulture) : "?";
    public string Date { get => _date; private set => Set(ref _date, value); }

    public void Tick()
    {
        var now = DateTime.Now;
        Time = now.ToString("t", CultureInfo.CurrentCulture);
        Date = now.ToString("ddd d MMM", CultureInfo.CurrentCulture);
        if (Notice is { } notice && notice.Until < DateTimeOffset.Now) Notice = null;
        RaiseNow();
    }

    // ---- the strip in the middle: the most pressing thing there is

    public Notice? Notice { get => _notice; set { if (Set(ref _notice, value)) RaiseNow(); } }
    private CalendarEvent? Next => agenda.NextToday(DateTime.Now);

    public bool HasNotice => Notice is not null;
    /// <summary>With nothing to say, the strip makes room for the rest. Music has a place of its own.</summary>
    public bool HasNow => Notice is not null || agenda.Timer is not null || Next is not null || OpenTodos > 0;
    public string NowIcon => Notice?.Icon ?? (agenda.Timer is not null ? "timer" : Next is not null ? "calendar" : "check");
    public string NowTitle
        => Notice?.Title
        ?? (agenda.Timer is { } timer ? Durations.Format(timer.Left(DateTimeOffset.Now))
        : Next is { } next ? next.Title
        : OpenTodos == 1 ? "1 to-do" : $"{OpenTodos} to-dos");
    public string NowDetail
        => Notice?.Detail
        ?? (agenda.Timer is { } timer ? timer.IsPaused ? "Paused" : timer.Label
        : Next is { } next ? next.Start.ToString("t", CultureInfo.CurrentCulture)
        : "");
    public double NowProgress => Notice is null && agenda.Timer is { } timer ? timer.Progress(DateTimeOffset.Now) : 0;
    private int OpenTodos => agenda.Todos.Count(t => !t.Done);

    public void RaiseNow() => Raise(nameof(HasNotice), nameof(HasNow), nameof(NowIcon), nameof(NowTitle), nameof(NowDetail), nameof(NowProgress),
        nameof(MediaProgress), nameof(MediaPosition), nameof(HasTimer), nameof(TimerLeft), nameof(TimerLabel), nameof(TimerProgress), nameof(TimerButton));

    // ---- timer

    public bool HasTimer => agenda.Timer is not null;
    public string TimerLeft => agenda.Timer is { } t ? Durations.Format(t.Left(DateTimeOffset.Now)) : "";
    public string TimerLabel => agenda.Timer is { Label.Length: > 0 } t ? t.Label : "Timer";
    public double TimerProgress => agenda.Timer?.Progress(DateTimeOffset.Now) ?? 0;
    public string TimerButton => agenda.Timer is { IsPaused: true } ? "play" : "pause";

    // ---- the Windows taskbar, let out for a moment

    private bool _peeking;
    public bool Peeking { get => _peeking; set { if (Set(ref _peeking, value)) Raise(nameof(PeekIcon), nameof(PeekTip)); } }
    public string PeekIcon => _peeking ? "down" : "up";
    public string PeekTip => _peeking ? "Put the Windows taskbar away" : "Show the Windows taskbar";

    // ---- media

    public NowPlaying? Media
    {
        get => _media;
        set { if (Set(ref _media, value)) { Raise(nameof(HasMedia), nameof(IsPlaying), nameof(MediaTip), nameof(PlayButton), nameof(MediaLength), nameof(CanNext), nameof(CanPrevious)); RaiseNow(); } }
    }
    public bool HasMedia => _media is not null;
    private string? _mediaTrouble;
    /// <summary>Why no player can be found, if there is a reason.</summary>
    public string? MediaTrouble { get => _mediaTrouble; set => Set(ref _mediaTrouble, value); }
    public bool IsPlaying => _media is { Playing: true };
    public string MediaTip => _media is { } m ? m.Artist.Length > 0 ? $"{m.Title}\n{m.Artist}" : m.Title : "Nothing is playing";
    public bool CanNext => _media?.CanNext ?? true;
    public bool CanPrevious => _media?.CanPrevious ?? true;
    public string PlayButton => _media is { Playing: true } ? "pause" : "play";
    public double MediaProgress => _media is { Length.Ticks: > 0 } m ? m.PositionAt(DateTimeOffset.Now) / m.Length : 0;
    public string MediaPosition => _media is { } m ? Durations.Format(m.PositionAt(DateTimeOffset.Now)) : "";
    public string MediaLength => _media is { Length.Ticks: > 0 } m ? Durations.Format(m.Length) : "";

    // ---- weather

    public WeatherReport? Weather { get => _weather; set { if (Set(ref _weather, value)) RaiseWeather(); } }
    public bool HasWeather => _weather is not null;
    public string WeatherIcon => _weather is { } w ? IconOf(w.Sky, w.IsDay) : "cloud";
    public string WeatherText => _weather is { } w ? Degrees(w.Temperature) : "";
    public string WeatherTip => _weather is { } w ? $"{w.Description} in {w.Place}" : "";
    public void RaiseWeather() => Raise(nameof(Weather), nameof(HasWeather), nameof(WeatherIcon), nameof(WeatherText), nameof(WeatherTip));

    public string Degrees(double celsius)
    {
        var shown = Math.Round(settings.Fahrenheit ? celsius * 9 / 5 + 32 : celsius);
        // Not "-0", and a real minus sign.
        return (shown == 0 ? "0" : shown.ToString("0", CultureInfo.InvariantCulture).Replace('-', '−')) + "°";
    }

    public static string IconOf(Sky sky, bool day = true) => sky switch
    {
        Sky.Clear => day ? "sun" : "moon",
        Sky.PartlyCloudy => day ? "partly" : "cloud",
        Sky.Fog => "fog",
        Sky.Rain => "rain",
        Sky.Snow => "snow",
        Sky.Storm => "storm",
        _ => "cloud",
    };

    // ---- system

    public bool ShowStats => settings.ShowStats;
    public Load? Load
    {
        get => _load;
        set
        {
            if (!Set(ref _load, value)) return;
            const int kept = 24;
            CpuTrend = [.. CpuTrend.TakeLast(kept - 1), Cpu];
            Raise(nameof(Cpu), nameof(CpuTrend), nameof(CpuText), nameof(Memory), nameof(MemoryText), nameof(MemoryDetail), nameof(Disk), nameof(DiskText), nameof(NetworkText), nameof(HasTemperature), nameof(TemperatureText));
        }
    }
    public IReadOnlyList<double> CpuTrend { get; set; } = [];
    public double Cpu => _load?.Cpu ?? 0;
    public string CpuText => $"{Cpu * 100:0}%";
    public double Memory => _load?.Memory ?? 0;
    public string MemoryText => $"{Memory * 100:0}%";
    public string MemoryDetail => _load is { } l ? $"{l.MemoryUsedGb:0.0} of {l.MemoryTotalGb:0} GB" : "";
    public double Disk => _load?.DiskUsed ?? 0;
    public string DiskText => _load is { } l ? $"{l.DiskFreeGb:0} GB free" : "";
    public string NetworkText => _load is { } l ? $"↓ {Speed(l.Down)}   ↑ {Speed(l.Up)}" : "";
    public bool HasTemperature => _load?.Temperature is not null;
    public string TemperatureText => _load?.Temperature is { } t ? Degrees(t) : "";
    public void RaiseSettings()
    {
        Raise(nameof(ShowStats), nameof(TemperatureText));
        RaiseWeather();
    }

    private static string Speed(double bytes) => bytes switch
    {
        >= 1e6 => $"{bytes / 1e6:0.0} MB/s",
        >= 1e3 => $"{bytes / 1e3:0} KB/s",
        _ => "0 KB/s",
    };

    public (float Level, bool Muted)? Volume { get => _volume; set { if (Set(ref _volume, value)) Raise(nameof(HasVolume), nameof(VolumeLevel), nameof(VolumeIcon), nameof(VolumeText)); } }
    public bool HasVolume => _volume is not null;
    public double VolumeLevel => (_volume?.Level ?? 0) * 100;
    public string VolumeIcon => _volume is null or { Muted: true } or { Level: 0 } ? "mute" : "volume";
    public string VolumeText => _volume is null ? "No sound output" : _volume.Value.Muted ? "Muted" : $"{VolumeLevel:0}%";

    public (int Percent, bool Charging)? Battery { get => _battery; set { if (Set(ref _battery, value)) Raise(nameof(HasBattery), nameof(BatteryText), nameof(BatteryIcon)); } }
    public bool HasBattery => _battery is not null;
    public string BatteryIcon => _battery is { Charging: true } ? "charging" : "battery";
    public string BatteryText => _battery is { } b ? $"{b.Percent}%" : "";
}
