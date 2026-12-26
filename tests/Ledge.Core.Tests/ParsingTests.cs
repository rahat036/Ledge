using Ledge.Core;

namespace Ledge.Core.Tests;

public class ParsingTests
{
    // A Saturday.
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0);

    [Theory]
    [InlineData("2+3*4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("-2^2", -4)]
    [InlineData("2^3^2", 512)]
    [InlineData("20% of 50", 10)]
    [InlineData("3,5*2", 7)]
    [InlineData("sqrt(16)+1", 5)]
    [InlineData("0.1+0.2", 0.3)]
    [InlineData("12/4=", 3)]
    public void Sums(string input, double expected)
    {
        Assert.True(Calculator.TryEvaluate(input, out var value));
        Assert.Equal(expected, value, 10);
    }

    [Theory]
    [InlineData("")]
    [InlineData("42")]
    [InlineData("1/0")]
    [InlineData("2+")]
    [InlineData("(1+2")]
    [InlineData("windows 11")]
    [InlineData("1..2+3")]
    public void Not_sums(string input) => Assert.False(Calculator.TryEvaluate(input, out _));

    [Fact]
    public void Deep_nesting_is_refused_rather_than_overflowing() => Assert.False(Calculator.TryEvaluate(new string('(', 50_000) + "1", out _));

    [Theory]
    [InlineData("20 c in f", "68 °F")]
    [InlineData("-40 f to c", "-40 °C")]
    [InlineData("5 miles to km", "8.0467 km")]
    [InlineData("1,5 kg in g", "1,500 g")]
    [InlineData("10 in to cm", "25.4 cm")]
    public void Conversions(string input, string expected)
    {
        Assert.True(UnitConverter.TryConvert(input, out var text));
        Assert.Equal(expected, text);
    }

    [Theory]
    [InlineData("5 kg in km")]
    [InlineData("5 bananas to kg")]
    public void Not_conversions(string input) => Assert.False(UnitConverter.TryConvert(input, out _));

    [Theory]
    [InlineData("10", 600, "")]
    [InlineData("10 tea", 600, "tea")]
    [InlineData("1h30m", 5400, "")]
    [InlineData("1.5h", 5400, "")]
    [InlineData("90s eggs", 90, "eggs")]
    [InlineData("2:30", 150, "")]
    [InlineData("5 minutes stretch", 300, "stretch")]
    [InlineData("5 meetings", 300, "meetings")]
    public void Lengths_of_time(string input, int seconds, string label)
    {
        Assert.True(Durations.TryParse(input, out var duration, out var rest));
        Assert.Equal(seconds, duration.TotalSeconds);
        Assert.Equal(label, rest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("tea")]
    [InlineData("25h")]
    [InlineData("99999999999999999999h")]
    public void Not_lengths_of_time(string input) => Assert.False(Durations.TryParse(input, out _, out _));

    [Fact]
    public void Countdown_pauses_extends_and_ends()
    {
        var start = new DateTimeOffset(Now, TimeSpan.Zero);
        var timer = Countdown.Start(TimeSpan.FromMinutes(10), "tea", start);
        Assert.Equal("10:00", Durations.Format(timer.Left(start)));

        timer.TogglePause(start.AddMinutes(4));
        Assert.Equal(TimeSpan.FromMinutes(6), timer.Left(start.AddHours(5)));
        Assert.False(timer.IsDone(start.AddHours(5)));

        timer.TogglePause(start.AddHours(5));
        timer.Extend(TimeSpan.FromMinutes(1), start.AddHours(5));
        Assert.Equal(TimeSpan.FromMinutes(7), timer.Left(start.AddHours(5)));
        Assert.True(timer.IsDone(start.AddHours(6)));
        Assert.Equal("1:01:05", Durations.Format(new TimeSpan(1, 1, 5)));
    }

    [Theory]
    [InlineData("Dentist tomorrow at 3pm", "Dentist", "2026-12-27T15:00", false)]
    [InlineData("Dentist at 3:30 pm tomorrow", "Dentist", "2026-12-27T15:30", false)]
    [InlineData("Standup monday 09:15", "Standup", "2026-12-28T09:15", false)]
    [InlineData("Call mum at 9", "Call mum", "2026-12-27T09:00", false)]
    [InlineData("Call mum at 18:00", "Call mum", "2026-12-26T18:00", false)]
    [InlineData("Rent due 3 January", "Rent due", "2027-01-03T00:00", true)]
    [InlineData("Rent due on Jan 3rd", "Rent due", "2027-01-03T00:00", true)]
    [InlineData("Party 31.12.", "Party", "2026-12-31T00:00", true)]
    [InlineData("Launch 2027-02-01 at 10", "Launch", "2027-02-01T10:00", false)]
    [InlineData("Gym saturday", "Gym", "2027-01-02T00:00", true)]
    [InlineData("Lunch 12pm tomorrow", "Lunch", "2026-12-27T12:00", false)]
    public void Events(string input, string title, string start, bool allDay)
        => Assert.Equal(new QuickEntry(title, DateTime.Parse(start), allDay), QuickAdd.Parse(input, Now));

    [Theory]
    [InlineData("Buy milk")]
    [InlineData("Read chapter 12")]
    [InlineData("Fix bug on 31.02. page")]
    [InlineData("Try version 3.5")]
    public void Todos_keep_their_text(string input) => Assert.Equal(new QuickEntry(input, null, false), QuickAdd.Parse(input, Now));

    [Fact]
    public void Intents_are_recognised()
    {
        Assert.Equal(new Intent.StartTimer(TimeSpan.FromMinutes(10), "tea"), Intents.Read("timer 10 tea", Now));
        Assert.Equal(new Intent.AddTodo("buy milk"), Intents.Read("todo buy milk", Now));
        Assert.Equal(new Intent.ShowWeather("Vienna"), Intents.Read("weather in Vienna", Now));
        Assert.Equal(new Intent.ShowWeather(""), Intents.Read("temperature", Now));
        Assert.Equal(new Intent.Answer("68 °F", "Conversion"), Intents.Read("20 c in f", Now));
        Assert.Equal(new Intent.Answer("1,024", "Calculator"), Intents.Read("2^10", Now));
        Assert.IsType<Intent.AddEvent>(Intents.Read("event dentist tomorrow", Now));
        Assert.Equal("https://github.com/search?q=a%26b%20c", Assert.IsType<Intent.OpenUrl>(Intents.Read("gh a&b c", Now)).Url.AbsoluteUri);
        Assert.Null(Intents.Read("visual studio", Now));
    }

    [Theory]
    [InlineData("github.com/dotnet", true)]
    [InlineData("https://example.test/a", true)]
    [InlineData("file:///C:/Windows/System32/cmd.exe", false)]
    [InlineData("javascript://alert", false)]
    [InlineData("ms-settings://x", false)]
    [InlineData("report.docx", false)]
    [InlineData("hello", false)]
    public void Only_web_addresses_open(string text, bool expected) => Assert.Equal(expected, Intents.TryReadAddress(text, out _));

    [Fact]
    public void Better_matches_come_first()
    {
        string[] names = ["Visual Studio Code", "Visual Studio Installer", "OneNote", "Notepad", "Paint", "Windows Terminal"];
        string Best(string q) => names.OrderByDescending(n => Fuzzy.Score(n, q)).First();
        Assert.Equal("Notepad", Best("note"));
        Assert.Equal("Visual Studio Code", Best("vsc"));
        Assert.Equal("Visual Studio Code", Best("vis code"));
        Assert.Equal("Windows Terminal", Best("term"));
        Assert.Equal(0, Fuzzy.Score("Paint", "xyz"));
    }
}
