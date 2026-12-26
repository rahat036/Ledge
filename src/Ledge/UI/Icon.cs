using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Ledge.UI;

/// <summary>A line icon in the colour of the text around it, drawn on a grid of 24 by 24.</summary>
internal sealed class Icon : FrameworkElement
{
    private const string Speaker = "M4 9.5v5h3.5l4.5 4v-13l-4.5 4z ";
    private const string HighCloud = "M7 14h10a4 4 0 0 0 .5-8a6 6 0 0 0-11.4 1.2a3.5 3.5 0 0 0 .9 6.8z ";

    private static readonly Dictionary<string, string> Paths = new()
    {
        ["search"] = "M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14z M16 16l4.5 4.5",
        ["play"] = "M8 5l11 7l-11 7z",
        ["pause"] = "M9 5.5v13 M15 5.5v13",
        ["next"] = "M6 5.5l9 6.5l-9 6.5z M18.5 5.5v13",
        ["previous"] = "M18 5.5l-9 6.5l9 6.5z M5.5 5.5v13",
        ["settings"] = "M4 7h9 M17 7h3 M15 5a2 2 0 1 0 0 4a2 2 0 1 0 0-4z M4 17h3 M11 17h9 M9 15a2 2 0 1 0 0 4a2 2 0 1 0 0-4z",
        ["timer"] = "M12 6a7.5 7.5 0 1 0 0 15a7.5 7.5 0 1 0 0-15z M12 10v3.5l2.5 1.5 M10 3h4",
        ["calendar"] = "M5 6h14v14h-14z M5 10.5h14 M9 3.5v4 M15 3.5v4",
        ["check"] = "M5 12.5l4.5 4.5l9.5-10",
        ["spark"] = "M11 4l1.8 5.200l5.200 1.800l-5.200 1.800l-1.800 5.200l-1.800-5.200l-5.200-1.800l5.200-1.800z M18.5 15.5v4 M16.500 17.500h4",
        ["plus"] = "M12 5v14 M5 12h14",
        ["close"] = "M6 6l12 12 M18 6l-12 12",
        ["pin"] = "M9 4h6l-1 6l3 3.5h-10l3-3.5z M12 13.5v6.5",
        ["trash"] = "M5 7h14 M9 7v-3h6v3 M7 7l1 13h8l1-13",
        ["link"] = "M10 14a4 4 0 0 0 6 .5l3-3a4 4 0 0 0-5.7-5.7l-1.5 1.5 M14 10a4 4 0 0 0-6-.5l-3 3a4 4 0 0 0 5.7 5.7l1.5-1.5",
        ["text"] = "M5 6h14 M5 12h14 M5 18h9",
        ["image"] = "M4 5h16v14h-16z M4 16l5-5l4 4l3-3l4 4 M15.5 8.8h.01",
        ["file"] = "M6 3h8l4 4v14h-12z M14 3v4h4",
        ["color"] = "M12 3.5c4 5 6 7.500 6 10.500a6 6 0 0 1-12 0c0-3 2-5.500 6-10.500z",
        ["volume"] = Speaker + "M15.5 9a4 4 0 0 1 0 6 M18 6.5a8 8 0 0 1 0 11",
        ["mute"] = Speaker + "M16 9.5l5 5 M21 9.5l-5 5",
        ["wifi"] = "M3 9.5a13 13 0 0 1 18 0 M6.5 13a8 8 0 0 1 11 0 M10 16.500a3 3 0 0 1 4 0 M12 19.5h.01",
        ["bluetooth"] = "M7 8l10 8l-5 4v-16l5 4l-10 8",
        ["sun"] = "M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8z M12 3v2 M12 19v2 M3 12h2 M19 12h2 M5.6 5.6l1.4 1.4 M17 17l1.4 1.4 M5.6 18.4l1.4-1.4 M17 7l1.4-1.4",
        ["moon"] = "M19 14.5a8 8 0 1 1-9.500-9.500a6.500 6.500 0 0 0 9.500 9.500z",
        ["cloud"] = "M7 18h10a4 4 0 0 0 .5-8a6 6 0 0 0-11.4 1.2a3.5 3.5 0 0 0 .9 6.8z",
        ["partly"] = "M8 19h9a3.500 3.500 0 0 0 .4-7a5 5 0 0 0-9.500 1a3 3 0 0 0 .1 6z M5.8 11.5a3.6 3.6 0 0 1 5.6-4.200 M8.500 2.800v1.200 M2.500 9h1.200 M4 4.500l.9 .9",
        ["fog"] = "M7 13h10a4 4 0 0 0 .5-8a6 6 0 0 0-11.4 1.2a3.5 3.5 0 0 0 .9 6.8z M5 17h14 M8 20.5h8",
        ["rain"] = HighCloud + "M8 17l-1 3 M12.5 17l-1 3 M17 17l-1 3",
        ["snow"] = HighCloud + "M8 17.5h.01 M12 20h.01 M16 17.5h.01",
        ["storm"] = HighCloud + "M12.5 14.500l-2.5 3.5h4l-2.5 3.5",
        ["cpu"] = "M7 7h10v10h-10z M10 4v3 M14 4v3 M10 17v3 M14 17v3 M4 10h3 M4 14h3 M17 10h3 M17 14h3",
        ["memory"] = "M3 8h18v8h-18z M7 8v4 M11 8v4 M15 8v4 M6 16v2.5 M18 16v2.5",
        ["disk"] = "M4 6h16v12h-16z M4 14h16 M16.5 16h.01",
        ["temperature"] = "M10 14v-9a2 2 0 0 1 4 0v9a4 4 0 1 1-4 0z M12 9v8",
        ["network"] = "M8 5v14 M4.5 15.5l3.5 3.5l3.5-3.5 M16 19v-14 M12.5 8.5l3.5-3.5l3.5 3.5",
        ["battery"] = "M3 8h15v8h-15z M21 10.5v3 M6 11v2 M9 11v2",
        ["charging"] = "M3 8h15v8h-15z M21 10.5v3 M11 9.5l-2 2.5h3l-2 2.5",
        ["power"] = "M12 3.5v8 M7 6.5a8 8 0 1 0 10 0",
        ["lock"] = "M6 11h12v9h-12z M8.5 11v-3.5a3.5 3.5 0 0 1 7 0v3.5",
        ["calculator"] = "M6 3h12v18h-12z M9 7h6 M9 12h.01 M12 12h.01 M15 12h.01 M9 16h.01 M12 16h.01 M15 16h.01",
        ["globe"] = "M12 3.5a8.5 8.5 0 1 0 0 17a8.5 8.5 0 1 0 0-17z M3.5 12h17 M12 3.5c-5 5-5 12 0 17 M12 3.5c5 5 5 12 0 17",
        ["up"] = "M6 14.5l6-6l6 6",
        ["down"] = "M6 9.5l6 6l6-6",
        ["left"] = "M14.5 6l-6 6l6 6",
        ["right"] = "M9.5 6l6 6l-6 6",
        ["note"] = "M9 18v-12l10-2v12 M6.500 15.500a2.500 2.500 0 1 0 0 5a2.500 2.500 0 1 0 0-5z M16.500 13.500a2.500 2.500 0 1 0 0 5a2.500 2.500 0 1 0 0-5z",
        ["app"] = "M4 5h16v14h-16z M4 9h16",
        ["clipboard"] = "M6 5h12v16h-12z M9 3h6v4h-6z",
    };

    private static readonly Dictionary<string, Geometry> Shapes = Paths.ToDictionary(p => p.Key, p =>
    {
        var shape = Geometry.Parse(p.Value);
        shape.Freeze();
        return shape;
    });

    public static Geometry Shape(string kind) => Shapes[kind];

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(Icon), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double), typeof(Icon), new FrameworkPropertyMetadata(18.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SolidProperty = DependencyProperty.Register(nameof(Solid), typeof(bool), typeof(Icon), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Icon), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public bool Solid { get => (bool)GetValue(SolidProperty); set => SetValue(SolidProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override Size MeasureOverride(Size available) => new(Size, Size);
    protected override Size ArrangeOverride(Size final) => new(Size, Size);

    protected override void OnRender(DrawingContext drawing)
    {
        if (Kind is null || !Shapes.TryGetValue(Kind, out var shape)) return;
        // Small icons need a relatively thicker line.
        var pen = new Pen(Foreground, Size < 20 ? 1.8 : 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        drawing.PushTransform(new ScaleTransform(Size / 24, Size / 24));
        drawing.DrawGeometry(Solid ? Foreground : null, pen, shape);
        drawing.Pop();
    }
}

/// <summary>A row of cells that keeps equal gaps between its children.</summary>
internal sealed class Row : Panel
{
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(Row), new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty EvenProperty = DependencyProperty.Register(nameof(Even), typeof(bool), typeof(Row), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }
    /// <summary>Share the whole width equally instead of giving each child what it asks for.</summary>
    public bool Even { get => (bool)GetValue(EvenProperty); set => SetValue(EvenProperty, value); }

    private List<UIElement> Shown => [.. InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed)];

    protected override Size MeasureOverride(Size available)
    {
        var shown = Shown;
        var gaps = Math.Max(0, shown.Count - 1) * Gap;
        double width = gaps, height = 0;
        foreach (var child in shown)
        {
            child.Measure(new Size(Even && !double.IsInfinity(available.Width) ? Math.Max(0, (available.Width - gaps) / shown.Count) : double.PositiveInfinity, available.Height));
            width += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(Even && !double.IsInfinity(available.Width) ? available.Width : width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var shown = Shown;
        var each = Math.Max(0, (final.Width - Math.Max(0, shown.Count - 1) * Gap) / Math.Max(1, shown.Count));
        double x = 0;
        foreach (var child in shown)
        {
            var width = Even ? each : child.DesiredSize.Width;
            child.Arrange(new Rect(x, 0, width, final.Height));
            x += width + Gap;
        }
        return final;
    }
}
