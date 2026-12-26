using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Ledge.UI;

/// <summary>A ring that fills up, from 0 to 1.</summary>
internal sealed class Ring : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Ring), new PropertyMetadata(0.0, (d, e) => ((Ring)d).Turn((double)e.NewValue)));
    private static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(Ring), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    private void Turn(double to)
    {
        var turn = Motion.Move(null, to, Theme.Animate ? 700 : 0);
        Timeline.SetDesiredFrameRate(turn, 24);
        BeginAnimation(ShownProperty, turn);
    }

    public Ring()
    {
        Loaded += (_, _) => Theme.Changed += InvalidateVisual;
        Unloaded += (_, _) => Theme.Changed -= InvalidateVisual;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        const double thick = 3;
        var radius = (Math.Min(ActualWidth, ActualHeight) - thick) / 2;
        if (radius <= 0) return;
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        drawing.DrawEllipse(null, new Pen((Brush)FindResource("Line"), thick), middle, radius, radius);
        // A full turn would start and end in the same point and draw nothing.
        var part = Math.Clamp((double)GetValue(ShownProperty), 0, 0.9999);
        if (part < 0.01) return;
        var angle = part * 2 * Math.PI;
        var arc = new StreamGeometry();
        using (var context = arc.Open())
        {
            context.BeginFigure(new Point(middle.X, middle.Y - radius), false, false);
            context.ArcTo(new Point(middle.X + radius * Math.Sin(angle), middle.Y - radius * Math.Cos(angle)), new Size(radius, radius), 0, part > 0.5, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        drawing.DrawGeometry(null, new Pen((Brush)FindResource("Accent"), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
    }
}

/// <summary>The last values as a small filled curve.</summary>
internal sealed class Trend : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(IReadOnlyList<double>), typeof(Trend), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Trend)d).Slide()));
    private static readonly DependencyProperty ShiftProperty = DependencyProperty.Register("Shift", typeof(double), typeof(Trend), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }

    public Trend() => ClipToBounds = true;

    /// <summary>The newest value comes in from the right.</summary>
    private void Slide()
    {
        if (!Theme.Animate || !IsVisible) return;
        var slide = Motion.Move(1, 0, 600);
        Timeline.SetDesiredFrameRate(slide, 24);
        BeginAnimation(ShiftProperty, slide);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (Values is not { Count: > 1 } values) return;
        // A quiet computer should look quiet, so small values stay small.
        var top = Math.Max(0.35, values.Max());
        var step = ActualWidth / (values.Count - 1);
        var shift = (double)GetValue(ShiftProperty) * step;
        Point At(int i) => new(i * step + shift, 1 + (ActualHeight - 2) * (1 - values[i] / top));

        StreamGeometry Curve(bool closed)
        {
            var shape = new StreamGeometry();
            using (var context = shape.Open())
            {
                context.BeginFigure(closed ? new Point(shift, ActualHeight) : At(0), closed, closed);
                if (closed) context.LineTo(At(0), false, true);
                for (var i = 1; i < values.Count; i++)
                {
                    var (from, to) = (At(i - 1), At(i));
                    var middle = (from.X + to.X) / 2;
                    context.BezierTo(new Point(middle, from.Y), new Point(middle, to.Y), to, !closed, true);
                }
                if (closed) context.LineTo(new Point(ActualWidth + shift, ActualHeight), false, true);
            }
            shape.Freeze();
            return shape;
        }
        drawing.DrawGeometry((Brush)FindResource("AccentSoft"), null, Curve(true));
        drawing.DrawGeometry(null, new Pen((Brush)FindResource("Accent"), 1.6) { LineJoin = PenLineJoin.Round }, Curve(false));
    }
}

/// <summary>The weather in colour.</summary>
internal sealed class SkyIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(SkyIcon), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double), typeof(SkyIcon), new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    private static readonly DependencyProperty PhaseProperty = DependencyProperty.Register("Phase", typeof(double), typeof(SkyIcon), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    private UIElement? _source;

    public SkyIcon()
    {
        Loaded += (_, _) =>
        {
            // Inside a button the whole button counts, otherwise the icon itself.
            DependencyObject? at = this;
            while (at is not null and not ButtonBase) at = VisualTreeHelper.GetParent(at);
            _source = at as UIElement ?? this;
            _source.MouseEnter += OnPlay;
            Play(1);
        };
        Unloaded += (_, _) => { if (_source is not null) _source.MouseEnter -= OnPlay; };
    }

    private void OnPlay(object sender, System.Windows.Input.MouseEventArgs e) => Play(2);

    /// <summary>The sun turns, rain and snow fall, clouds drift. After that it rests.</summary>
    private void Play(int rounds)
    {
        if (Theme.Animate) BeginAnimation(PhaseProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.5)) { RepeatBehavior = new RepeatBehavior(rounds), FillBehavior = FillBehavior.Stop });
    }

    private static readonly Brush Sun = Ball("#FFE58A", "#F79A2B");
    private static readonly Brush Moon = Ball("#FFF4CF", "#CDB878");
    private static readonly Brush Cloud = Fall("#FFFFFF", "#9FB2D8");
    private static readonly Brush DarkCloud = Fall("#C3CEE6", "#7486B0");
    private static readonly Brush Water = Fall("#6CC5FF", "#2E7FE8");
    private static readonly Brush Flash = Fall("#FFE066", "#FFA726");
    private static readonly Pen Rays = Line("#F9B33C", 1.7);
    private static readonly Pen Drops = Line("#4DA6FF", 1.8);
    private static readonly Pen Mist = Line("#A9B7D3", 1.8);

    private static readonly Geometry Low = Shape("M7 20h10.500a4.300 4.300 0 0 0 .4-8.600a6.200 6.200 0 0 0-11.800 1.300a3.700 3.700 0 0 0 .9 7.300z");
    private static readonly Geometry High = Shape("M7 15.500h10.500a4.300 4.300 0 0 0 .4-8.600a6.200 6.200 0 0 0-11.800 1.300a3.700 3.700 0 0 0 .9 7.300z");
    private static readonly Geometry Crescent = Shape("M19.500 14.500a8.200 8.200 0 1 1-10-10.200a6.700 6.700 0 0 0 10 10.200z");
    private static readonly Geometry SunRays = Shape("M12 1.800v2 M12 20.200v2 M1.800 12h2 M20.200 12h2 M4.800 4.800l1.400 1.400 M17.800 17.800l1.400 1.400 M4.800 19.200l1.400-1.400 M17.800 6.200l1.400-1.400");
    private static readonly Geometry Bolt = Shape("M13 12.500l-4 5.500h3l-1 4.500l4.500-6h-3z");

    protected override Size MeasureOverride(Size available) => new(Size, Size);
    protected override Size ArrangeOverride(Size final) => new(Size, Size);

    protected override void OnRender(DrawingContext drawing)
    {
        var phase = (double)GetValue(PhaseProperty);
        var drift = Math.Sin(phase * 2 * Math.PI) * 1.4;
        void Draw(Brush? fill, Pen? pen, Geometry shape, double x = 0)
        {
            drawing.PushTransform(new TranslateTransform(x, 0));
            drawing.DrawGeometry(fill, pen, shape);
            drawing.Pop();
        }

        // Transparent, but it makes the whole square answer to the pointer.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        drawing.PushTransform(new ScaleTransform(Size / 24, Size / 24));
        switch (Kind)
        {
            case "sun":
                drawing.PushTransform(new RotateTransform(phase * 90, 12, 12));
                drawing.DrawGeometry(null, Rays, SunRays);
                drawing.Pop();
                drawing.DrawEllipse(Sun, null, new Point(12, 12), 5.6, 5.6);
                break;
            case "moon":
                drawing.PushTransform(new RotateTransform(drift * 6, 12, 12));
                drawing.DrawGeometry(Moon, null, Crescent);
                drawing.Pop();
                break;
            case "partly":
                drawing.DrawEllipse(Sun, null, new Point(9, 8.5 - Math.Abs(drift) * 0.8), 5.6, 5.6);
                Draw(Cloud, null, Low, drift);
                break;
            case "fog":
                Draw(Cloud, null, High, drift * 0.5);
                drawing.DrawLine(Mist, new Point(5 + drift, 18.5), new Point(19 + drift, 18.5));
                drawing.DrawLine(Mist, new Point(8 - drift, 21.8), new Point(16 - drift, 21.8));
                break;
            case "rain":
                for (var i = 0; i < 3; i++)
                {
                    // Each drop starts a little later than the one before.
                    var fall = (phase * 2 + i / 3.0 * Math.Ceiling(phase)) % 1 * 3;
                    var x = 8 + i * 4.5;
                    drawing.DrawLine(Drops, new Point(x - fall * 0.35, 17 + fall), new Point(x - 1.2 - fall * 0.35, 20 + fall));
                }
                Draw(DarkCloud, null, High, drift * 0.5);
                break;
            case "snow":
                for (var i = 0; i < 3; i++)
                {
                    var fall = (phase + i / 3.0) % 1 * 5;
                    drawing.DrawEllipse(Water, null, new Point(7.5 + i * 4.5 + Math.Sin(fall * 1.5) * 0.7, 17.4 + fall), 1.3, 1.3);
                }
                Draw(Cloud, null, High, drift * 0.5);
                break;
            case "storm":
                drawing.PushOpacity(phase is > 0.1 and < 0.18 or > 0.3 and < 0.36 ? 0.15 : 1);
                drawing.DrawGeometry(Flash, null, Bolt);
                drawing.Pop();
                Draw(DarkCloud, null, High, drift * 0.5);
                break;
            default:
                Draw(Cloud, null, Low, drift);
                break;
        }
        drawing.Pop();
    }

    private static T Freeze<T>(T item) where T : Freezable
    {
        item.Freeze();
        return item;
    }
    private static Geometry Shape(string path) => Freeze(Geometry.Parse(path));
    private static Brush Fall(string from, string to) => Freeze(new LinearGradientBrush(Theme.Parse(from), Theme.Parse(to), 90));
    private static Brush Ball(string from, string to) => Freeze(new RadialGradientBrush(Theme.Parse(from), Theme.Parse(to)) { GradientOrigin = new Point(0.35, 0.3) });
    private static Pen Line(string color, double thick) => Freeze(new Pen(new SolidColorBrush(Theme.Parse(color)), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
}
