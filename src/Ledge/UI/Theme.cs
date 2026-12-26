using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.Core;
using Ledge.Platform;
using Microsoft.Win32;

namespace Ledge.UI;

/// <summary>Colours are looked up by name everywhere, so changing them here changes every open window.</summary>
internal static class Theme
{
    public static readonly IReadOnlyDictionary<string, string> Accents = new Dictionary<string, string>
    {
        ["Apricot"] = "#F2A65A",
        ["Spruce"] = "#58C29B",
        ["Sky"] = "#6CB2F5",
        ["Rose"] = "#F0809C",
    };

    /// <summary>The picture behind the glass. Null when the user prefers plain colours.</summary>
    public static BitmapSource? Glass { get; private set; }
    public static bool IsDark { get; private set; }
    public static event Action? Changed;

    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static void Apply(Settings settings)
    {
        var dark = settings.Theme switch { ThemeChoice.Dark => true, ThemeChoice.Light => false, _ => WindowsIsDark() };
        IsDark = dark;
        _animate = settings.Animate;
        var r = Application.Current.Resources;
        void Put(string name, string darkColor, string lightColor) => r[name] = Brush(Parse(dark ? darkColor : lightColor));

        var wallpaper = Wallpaper.Load();
        var accent = settings.AccentColor switch
        {
            "Windows" => WindowsAccent(),
            "Wallpaper" => wallpaper?.Accent ?? Parse(Accents["Apricot"]),
            var name => Parse(Accents.GetValueOrDefault(name, "#F2A65A")),
        };
        Glass = settings.Glass ? wallpaper?.Glass(dark) ?? PlainGlass(accent, dark) : null;

        Put("Surface", "#1B2426", "#FFFFFF");
        // Menus and tips are windows of their own, with nothing behind them to shine through.
        Put("Popup", "#263236", "#FFFFFF");
        Put("Text", "#F0F5F4", "#141D1B");
        if (Glass is null)
        {
            Put("Back", "#131A1C", "#F1F5F4");
            Put("Raised", "#263236", "#E4EBE9");
            Put("Line", "#324146", "#CBD6D3");
            Put("Quiet", "#9AADAD", "#52625F");
        }
        else
        {
            Put("Back", "#47000000", "#73FFFFFF");
            Put("Raised", "#1FFFFFFF", "#14000000");
            Put("Line", "#38FFFFFF", "#29000000");
            Put("Quiet", "#BCCAC9", "#42504D");
        }
        Put("Tint", "#94101618", "#94FFFFFF");
        r["Gloss"] = Down(dark ? "#24FFFFFF" : "#8CFFFFFF", "#00FFFFFF");
        r["Rim"] = Down(dark ? "#5CFFFFFF" : "#F2FFFFFF", dark ? "#1FFFFFFF" : "#66FFFFFF");
        r["Sheen"] = Down(dark ? "#40FFFFFF" : "#99FFFFFF", dark ? "#12FFFFFF" : "#33FFFFFF");
        r["Edge"] = Down(dark ? "#4DFFFFFF" : "#33000000", dark ? "#14FFFFFF" : "#14000000");
        r["Glow"] = Freeze(new RadialGradientBrush(Color.FromArgb((byte)(dark ? 0x6B : 0x59), accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B)));
        // Lines and icons are thin. On a light ground a bright accent has to be deeper to be seen; filled areas keep it bright.
        var thin = accent;
        while (!dark && Luminance(thin) > 0.2) thin = Mix(Colors.Black, thin, 0.06);
        r["Accent"] = Brush(thin);
        // Lit from above, like everything else.
        r["AccentGloss"] = Freeze(new LinearGradientBrush(
        [
            new GradientStop(Mix(Colors.White, accent, 0.34), 0),
            new GradientStop(Mix(Colors.White, accent, 0.08), 0.48),
            new GradientStop(accent, 0.52),
            new GradientStop(Mix(Colors.Black, accent, 0.10), 1),
        ], new Point(0, 0), new Point(0, 1)));
        // Whichever is easier to read on the accent.
        r["OnAccent"] = Brush(Luminance(accent) > 0.25 ? Parse("#17211F") : Colors.White);
        r["AccentSoft"] = Glass is null
            ? Brush(Mix(accent, Parse(dark ? "#1B2426" : "#FFFFFF"), 0.24))
            : Brush(Color.FromArgb((byte)(dark ? 0x4D : 0x66), accent.R, accent.G, accent.B));
        r["Clear"] = Brushes.Transparent;
        Changed?.Invoke();
    }

    /// <summary>For a desktop without a picture: a soft blend made of the accent.</summary>
    private static BitmapSource PlainGlass(Color accent, bool dark)
    {
        var other = Color.FromRgb(accent.B, accent.R, accent.G);
        var ground = Parse(dark ? "#1B2426" : "#FFFFFF");
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
            context.DrawRectangle(new LinearGradientBrush(Mix(accent, ground, 0.45), Mix(other, ground, 0.4), 30), null, new Rect(0, 0, 160, 90));
        var image = new RenderTargetBitmap(160, 90, 96, 96, PixelFormats.Pbgra32);
        image.Render(drawing);
        image.Freeze();
        return image;
    }

    private static LinearGradientBrush Down(string from, string to) => Freeze(new LinearGradientBrush(Parse(from), Parse(to), 90));

    private static T Freeze<T>(T brush) where T : Freezable
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>For the outline Windows draws, which cannot be transparent.</summary>
    public static Color Outline => Mix(((SolidColorBrush)Application.Current.Resources["Accent"]).Color, Parse("#5A696C"), 0.35);

    /// <summary>Not when Windows is told to show no animations either.</summary>
    public static bool Animate => _animate && SystemParameters.ClientAreaAnimation;
    private static bool _animate = true;

    private static bool WindowsIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Personalize);
        return key?.GetValue("AppsUseLightTheme") is not int light || light == 0;
    }

    private static Color WindowsAccent()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
        // Stored as alpha, blue, green, red.
        return key?.GetValue("AccentColor") is int abgr ? Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16)) : Parse("#6CB2F5");
    }

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color Mix(Color a, Color b, double part)
    {
        byte Of(byte x, byte y) => (byte)Math.Round(x * part + y * (1 - part));
        return Color.FromRgb(Of(a.R, b.R), Of(a.G, b.G), Of(a.B, b.B));
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte c) => c / 255.0 is var v && v <= 0.03928 ? v / 12.92 : Math.Pow((c / 255.0 + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}

internal sealed class RoundConverter : IValueConverter
{
    public object Convert(object? value, Type target, object? parameter, CultureInfo culture) => new CornerRadius((double)value!);
    public object ConvertBack(object? value, Type target, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Shows something only when there is something: true, a text that is not empty, or anything not null.</summary>
internal sealed class WhenConverter : IValueConverter
{
    public bool Not { get; set; }

    public object Convert(object? value, Type target, object? parameter, CultureInfo culture)
    {
        var there = value switch { null => false, bool b => b, string s => s.Length > 0, int i => i != 0, _ => true };
        return there != Not ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type target, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
