namespace Ledge.Core;

public enum Alpha { None, Straight, Premultiplied }

public static class Transparency
{
    /// <summary>
    /// Finds out how a picture from Windows stores its transparency, which it does not say. Read the wrong way,
    /// soft edges turn into bright, jagged ones.
    /// </summary>
    /// <param name="pixels">Blue, green, red and alpha for each pixel.</param>
    public static Alpha Of(ReadOnlySpan<byte> pixels)
    {
        var any = false;
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            any |= alpha != 0;
            // A colour that was multiplied by its alpha cannot be larger than it.
            if (alpha != 0 && (pixels[i] > alpha || pixels[i + 1] > alpha || pixels[i + 2] > alpha)) return Alpha.Straight;
        }
        return any ? Alpha.Premultiplied : Alpha.None;
    }
}
