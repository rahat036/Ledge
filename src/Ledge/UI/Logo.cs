using System.Windows;
using System.Windows.Media;

namespace Ledge.UI;

/// <summary>The logo: an L made of two glass bars, one resting on the other. The same shape as in Assets/logo.svg.</summary>
internal sealed class Logo : FrameworkElement
{
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double), typeof(Logo), new FrameworkPropertyMetadata(24.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>With the dark tile of the app icon. Without it the L stands alone, as on the bar.</summary>
    public bool Tile { get; set; }

    private static readonly Brush Upright = Blend("#8F7BFF", "#5A48F0", new Point(0, 1));
    private static readonly Brush Shelf = Blend("#EB35E0FF", "#EB3B82FF", new Point(1, 0));
    private static readonly Brush Overlap = Plain("#33FFFFFF");
    private static readonly Brush Ground = Blend("#1B1740", "#0B1030", new Point(1, 1));
    private static readonly Brush Shine = Blend("#38FFFFFF", "#00FFFFFF", new Point(0, 0.55));
    private static readonly Pen Edge = Line();
    private static readonly Geometry Shared = Shape("M94 152h28v28a28 28 0 0 1-28 28a28 28 0 0 1 0-56z");

    protected override Size MeasureOverride(Size available) => new(Size, Size);
    protected override Size ArrangeOverride(Size final) => new(Size, Size);

    protected override void OnRender(DrawingContext drawing)
    {
        // The whole square answers to the pointer.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        // Alone, the L fills the square; on the tile it has room around it.
        if (Tile) drawing.PushTransform(new ScaleTransform(Size / 256, Size / 256));
        else drawing.PushTransform(new MatrixTransform(Size / 172, 0, 0, Size / 172, -47 * Size / 172, -42 * Size / 172));
        if (Tile) drawing.DrawRoundedRectangle(Ground, null, new Rect(8, 8, 240, 240), 58, 58);
        drawing.DrawRoundedRectangle(Upright, null, new Rect(66, 48, 56, 160), 28, 28);
        drawing.DrawRoundedRectangle(Shelf, null, new Rect(66, 152, 134, 56), 28, 28);
        drawing.DrawGeometry(Overlap, null, Shared);
        if (Tile)
        {
            drawing.DrawRoundedRectangle(Shine, null, new Rect(8, 8, 240, 240), 58, 58);
            drawing.DrawRoundedRectangle(null, Edge, new Rect(9.5, 9.5, 237, 237), 56.5, 56.5);
        }
        drawing.Pop();
    }

    private static T Freeze<T>(T item) where T : Freezable
    {
        item.Freeze();
        return item;
    }
    private static Brush Blend(string from, string to, Point end) => Freeze(new LinearGradientBrush(Theme.Parse(from), Theme.Parse(to), new Point(0, 0), end));
    private static Brush Plain(string color) => Freeze(new SolidColorBrush(Theme.Parse(color)));
    private static Pen Line() => Freeze(new Pen(Plain("#2EFFFFFF"), 3));
    private static Geometry Shape(string path) => Freeze(Geometry.Parse(path));
}
