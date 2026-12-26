using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ledge.Platform;

/// <summary>A small, blurred copy of the wallpaper for the glass, and the colour that stands out in it.</summary>
internal sealed class Wallpaper
{
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint size, [Out] char[] text, uint flags);

    // Glass hides all detail anyway, so a tiny picture is enough.
    private const int Width = 256;

    private static (string Path, DateTime Changed) _known;
    private static Wallpaper? _last;

    private readonly byte[] _pixels;
    private readonly int _height;

    public Color? Accent { get; }

    private Wallpaper(byte[] pixels, int height)
    {
        (_pixels, _height) = (pixels, height);
        Accent = FindAccent(pixels);
        for (var i = 0; i < 3; i++) Blur(pixels, Width, height, 7);
    }

    /// <summary>Null when there is no picture, only a colour.</summary>
    public static Wallpaper? Load()
    {
        try
        {
            const uint getWallpaper = 0x73;
            var text = new char[1024];
            if (!SystemParametersInfo(getWallpaper, (uint)text.Length, text, 0)) return null;
            var path = new string(text).TrimEnd('\0');
            if (!File.Exists(path)) return null;
            var stamp = (path, File.GetLastWriteTimeUtc(path));
            if (stamp == _known) return _last;

            _last = null;
            _known = stamp;
            if (Pictures.Decode(File.ReadAllBytes(path), Width) is not { } image) return null;
            var plain = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
            var pixels = new byte[Width * 4 * plain.PixelHeight];
            plain.CopyPixels(pixels, Width * 4, 0);
            return _last = new Wallpaper(pixels, plain.PixelHeight);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            Log.Write("wallpaper", e);
            return null;
        }
    }

    /// <summary>Darker for the dark theme and paler for the light one, so text on the glass stays readable over any picture.</summary>
    public BitmapSource Glass(bool dark)
    {
        var pixels = new byte[_pixels.Length];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var grey = (_pixels[i] + _pixels[i + 1] + _pixels[i + 2]) / 3.0;
            for (var c = 0; c < 3; c++)
            {
                var vivid = Math.Clamp(grey + (_pixels[i + c] - grey) * 1.5, 0, 255);
                pixels[i + c] = (byte)(dark ? vivid * 0.55 : 255 - (255 - vivid) * 0.5);
            }
        }
        var image = BitmapSource.Create(Width, _height, 96, 96, PixelFormats.Bgr32, null, pixels, Width * 4);
        image.Freeze();
        return image;
    }

    private static void Blur(byte[] pixels, int width, int height, int radius)
    {
        var line = new byte[Math.Max(width, height)];
        void Run(int start, int step, int count)
        {
            int At(int i) => pixels[start + Math.Clamp(i, 0, count - 1) * step];
            var sum = 0;
            for (var i = -radius; i <= radius; i++) sum += At(i);
            for (var i = 0; i < count; i++)
            {
                line[i] = (byte)(sum / (2 * radius + 1));
                sum += At(i + radius + 1) - At(i - radius);
            }
            for (var i = 0; i < count; i++) pixels[start + i * step] = line[i];
        }
        for (var c = 0; c < 3; c++)
        {
            for (var y = 0; y < height; y++) Run(y * width * 4 + c, 4, width);
            for (var x = 0; x < width; x++) Run(x * 4 + c, width * 4, height);
        }
    }

    /// <summary>The hue with the most colourful pixels, made bright enough to be an accent. Null for a grey picture.</summary>
    private static Color? FindAccent(byte[] pixels)
    {
        const int bins = 24;
        var weight = new double[bins];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var (hue, saturation, value) = ToHsv(pixels[i + 2], pixels[i + 1], pixels[i]);
            // Squared, because a small strong colour catches the eye more than a large dull one.
            weight[(int)(hue / 360 * bins) % bins] += saturation * saturation * value;
        }
        var best = Array.IndexOf(weight, weight.Max());
        return weight[best] < pixels.Length / 4 * 0.008 ? null : FromHsv((best + 0.5) * 360 / bins, 0.58, 0.95);
    }

    private static (double Hue, double Saturation, double Value) ToHsv(byte r, byte g, byte b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), range = max - min;
        if (range == 0) return (0, 0, max / 255);
        var hue = max == r ? (g - b) / range : max == g ? 2 + (b - r) / range : 4 + (r - g) / range;
        return ((hue * 60 + 360) % 360, range / max, max / 255);
    }

    private static Color FromHsv(double hue, double saturation, double value)
    {
        byte Part(double n)
        {
            var k = (n + hue / 60) % 6;
            return (byte)Math.Round(255 * (value - value * saturation * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1))));
        }
        return Color.FromRgb(Part(5), Part(3), Part(1));
    }
}
