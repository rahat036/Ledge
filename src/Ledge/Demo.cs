using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge;

/// <summary>Made-up data for screenshots and for working on the interface. Nothing is read from the computer or saved.</summary>
internal static class Demo
{
    private static readonly (string Name, string Icon, string Color)[] Programs =
    [
        ("Files", "file", "#E0B34C"), ("Browser", "globe", "#4C8FD9"), ("Mail", "link", "#C9607A"), ("Code", "text", "#5A6FD1"), ("Terminal", "right", "#3C4A50"), ("Notes", "clipboard", "#4FA57F"),
        ("Music", "note", "#D9774C"), ("Photos", "image", "#8A63C7"), ("Calculator", "calculator", "#5B7F8C"), ("Calendar", "calendar", "#C9584C"), ("Paint", "color", "#3E9DA8"), ("Settings", "settings", "#6B7A80"),
    ];
    private static readonly string[] Names = [.. Programs.Select(p => p.Name)];

    public static readonly List<OpenWindow> Windows =
    [
        new(1, "Project plan", "demo-Notes", ""), new(2, "Inbox (3)", "demo-Mail", ""), new(3, "Program.cs", "demo-Code", ""),
        new(4, "Weather in the mountains", "demo-Browser", ""), new(5, "~/ledge", "demo-Terminal", ""),
    ];

    public static void Fill(Shell shell)
    {
        var now = DateTime.Now;
        foreach (var (name, icon, color) in Programs) Icons.Put("demo-" + name, Picture(icon, color));
        // Fixed, so pictures of the interface can be compared.
        shell.SetCatalog([.. Names.Order().Select(n => new PinnedApp("demo-" + n, n))]);
        shell.Settings.Pins = [.. Names.Take(6).Select(n => new PinnedApp("demo-" + n, n))];
        foreach (var name in Names.Take(6)) shell.Live.Apps.Add(new BarApp("demo-" + name, name) { Pinned = true, Icon = Icons.Get("demo-" + name) });
        shell.Live.Apps[1].Windows = [Windows[3], Windows[1]];
        shell.Live.Apps[3].Windows = [Windows[2]];
        shell.Live.Apps[3].Active = true;
        shell.Live.Apps[4].Windows = [Windows[4]];

        shell.Agenda.Add("Buy coffee beans", now);
        shell.Agenda.Add("Reply to the landlord", now);
        shell.Agenda.Add("Book train tickets", now);
        shell.Agenda.Todos[2].Done = true;
        shell.Agenda.AddEvent(new QuickEntry("Design review", now.Date.AddHours(23).AddMinutes(30), false));
        shell.Agenda.AddEvent(new QuickEntry("Company holiday", now.Date, true));
        shell.Agenda.AddEvent(new QuickEntry("Dentist", now.Date.AddDays(1).AddHours(15), false));
        shell.Agenda.AddEvent(new QuickEntry("Release", now.Date.AddDays(4).AddHours(10), false));

        shell.Live.Media = new NowPlaying("Slow Morning", "The Example Trio", true, TimeSpan.FromSeconds(83), TimeSpan.FromSeconds(214), Cover(), DateTimeOffset.Now);
        shell.Live.UserName = "Alex";
        shell.Live.CpuTrend = [0.12, 0.15, 0.11, 0.2, 0.34, 0.22, 0.18, 0.4, 0.31, 0.2, 0.16, 0.14, 0.22, 0.45, 0.38, 0.24, 0.19, 0.17, 0.28, 0.33, 0.21, 0.18, 0.2];
        shell.Live.Load = new Load(0.23, 0.58, 18.6, 32, 0.61, 372, 1.4e6, 86e3, 47);
        shell.Live.Volume = (0.42f, false);
        shell.Live.Battery = (82, false);

        double[] warmth = [-1, 0, 1, 3, 4, 4, 3, 2, 0, -1, -2, -3];
        int[] rain = [0, 0, 10, 10, 20, 35, 55, 70, 60, 30, 10, 0];
        shell.Live.Weather = new WeatherReport("Vienna, Austria", -1.2, -4.6, 74, 11, 2, true,
            [.. warmth.Select((t, i) => new HourForecast(now.Date.AddHours(9 + i), t, Sky.Cloudy, rain[i]))],
            [.. new (double High, double Low, Sky Sky)[] { (4, -3, Sky.PartlyCloudy), (2, -4, Sky.Snow), (1, -6, Sky.Snow), (3, -5, Sky.Clear), (6, -1, Sky.Cloudy), (7, 2, Sky.Rain) }.Select((d, i) => new DayForecast(now.Date.AddDays(i), d.High, d.Low, d.Sky))]);

        var time = DateTimeOffset.Now;
        var history = shell.Clipboard.History;
        history.Clips.Clear();
        history.AddText("ssh deploy@staging.example.com", time.AddHours(-3));
        history.Clips[0].Pinned = true;
        history.AddFiles([@"C:\Work\Budget 2027.xlsx", @"C:\Work\Notes.docx"], time.AddMinutes(-48));
        history.AddText("The meeting moves to Thursday at ten. Could you bring the numbers for the first quarter and the list of open questions?", time.AddMinutes(-31));
        history.AddText("#58C29B", time.AddMinutes(-12));
        history.AddText("https://learn.microsoft.com/dotnet/desktop/wpf/", time.AddMinutes(-4));
        history.AddText("dotnet publish -c Release", time.AddSeconds(-20));
    }

    private static DrawingImage Picture(string icon, string color)
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawRoundedRectangle(new SolidColorBrush(UI.Theme.Parse(color)), null, new Rect(0, 0, 40, 40), 10, 10);
            context.PushTransform(new TranslateTransform(8, 8));
            context.DrawGeometry(null, new Pen(Brushes.White, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, UI.Icon.Shape(icon));
        }
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private static ImageSource Cover()
    {
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xF2, 0xA6, 0x5A), Color.FromRgb(0x2F, 0x5D, 0x62), 60), null, new Rect(0, 0, 120, 120));
            context.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFB, 0xE3, 0xC4)), null, new Point(78, 44), 20, 20);
            context.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x17, 0x2B, 0x2E)), null, Geometry.Parse("M0 92 L34 58 L62 84 L88 62 L120 90 L120 120 L0 120 Z"));
        }
        var image = new RenderTargetBitmap(120, 120, 96, 96, PixelFormats.Pbgra32);
        image.Render(drawing);
        image.Freeze();
        return image;
    }
}
