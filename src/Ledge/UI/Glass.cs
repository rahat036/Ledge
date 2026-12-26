using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>A piece of glass with round corners and a shadow. The bar is made of several, a panel is one.</summary>
internal sealed class Island : ContentControl
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(double), typeof(Island), new PropertyMetadata(24.0));
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    /// <summary>Glide to a new width instead of jumping, when the content changes.</summary>
    public bool Flows { get; set; }
    private static readonly DependencyProperty WidthNowProperty = DependencyProperty.Register("WidthNow", typeof(double), typeof(Island), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    private double _wanted = -1;

    protected override Size MeasureOverride(Size available)
    {
        var size = base.MeasureOverride(available);
        if (!Flows) return size;
        if (Math.Abs(size.Width - _wanted) > 0.5)
        {
            var from = (double)GetValue(WidthNowProperty);
            var jump = _wanted < 0 || !Theme.Animate;
            _wanted = size.Width;
            BeginAnimation(WidthNowProperty, Motion.Move(jump ? size.Width : from, size.Width, jump ? 0 : 340));
            if (jump) return size;
        }
        return new Size(Math.Min(available.Width, Math.Max(0, (double)GetValue(WidthNowProperty))), size.Height);
    }

    public Island()
    {
        Focusable = false;
        SetResourceReference(TemplateProperty, "IslandTemplate");
    }
}

/// <summary>
/// The glass itself: the blurred wallpaper that lies behind it, a tint, and light along the edge.
/// It is painted rather than left to Windows, which turns its own glass off for windows without the focus, like the bar.
/// </summary>
internal sealed class GlassLayer : FrameworkElement
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(double), typeof(GlassLayer), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    private Point _painted;

    public GlassLayer()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) =>
        {
            Theme.Changed += InvalidateVisual;
            LayoutUpdated += OnLayout;
            InvalidateVisual();
        };
        Unloaded += (_, _) =>
        {
            Theme.Changed -= InvalidateVisual;
            LayoutUpdated -= OnLayout;
        };
    }

    /// <summary>The wallpaper stays where it is when the glass moves over it.</summary>
    private void OnLayout(object? sender, EventArgs e)
    {
        if (Theme.Glass is not null && PresentationSource.FromVisual(this) is not null && Corner() != _painted) InvalidateVisual();
    }

    // Measured from the window, because a panel that slides in must not repaint on every step.
    private Point Corner()
    {
        var window = Window.GetWindow(this);
        if (window is null) return default;
        var inside = TranslatePoint(new Point(), window);
        var place = window.PointToScreen(new Point());
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new Point(Math.Round(place.X + inside.X * scale), Math.Round(place.Y + inside.Y * scale));
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var area = new Rect(RenderSize);
        if (area.Width < 1 || area.Height < 1) return;
        var radius = Math.Min(Radius, Math.Min(area.Width, area.Height) / 2);

        if (Theme.Glass is not { } glass || PresentationSource.FromVisual(this) is null)
        {
            drawing.DrawRoundedRectangle((Brush)FindResource("Surface"), null, area, radius, radius);
        }
        else
        {
            _painted = Corner();
            var monitor = Native.MonitorFromPoint(new Native.Point { X = (int)_painted.X, Y = (int)_painted.Y }, 2);
            var screen = Native.InfoOf(monitor).Bounds;
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            // The wallpaper fills the screen and is cut at the sides, which is how Windows shows it unless told otherwise.
            var fill = Math.Max((double)screen.Width / glass.PixelWidth, (double)screen.Height / glass.PixelHeight);
            double width = glass.PixelWidth * fill, height = glass.PixelHeight * fill;
            var picture = new ImageBrush(glass)
            {
                ViewportUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill,
                Viewport = new Rect((screen.Left + (screen.Width - width) / 2 - _painted.X) / scale, (screen.Top + (screen.Height - height) / 2 - _painted.Y) / scale, width / scale, height / scale),
            };
            drawing.DrawRoundedRectangle(picture, null, area, radius, radius);
            drawing.DrawRoundedRectangle((Brush)FindResource("Tint"), null, area, radius, radius);
            drawing.DrawRoundedRectangle((Brush)FindResource("Gloss"), null, area, radius, radius);
        }
        var edge = new Rect(0.5, 0.5, area.Width - 1, area.Height - 1);
        drawing.DrawRoundedRectangle(null, new Pen((Brush)FindResource("Rim"), 1), edge, radius, radius);
    }
}

/// <summary>A soft light in the accent colour that follows the pointer.</summary>
internal sealed class GlowLayer : FrameworkElement
{
    private const double Reach = 170;

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(double), typeof(GlowLayer), new PropertyMetadata(0.0));
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    private readonly TranslateTransform _place = new();
    private Window? _window;
    private bool _lit;

    public GlowLayer()
    {
        IsHitTestVisible = false;
        Opacity = 0;
        SizeChanged += (_, e) =>
        {
            var radius = Math.Min(Radius, Math.Min(e.NewSize.Width, e.NewSize.Height) / 2);
            Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
        };
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is null) return;
            _window.PreviewMouseMove += OnMove;
            _window.MouseLeave += OnLeave;
            Theme.Changed += InvalidateVisual;
        };
        Unloaded += (_, _) =>
        {
            if (_window is null) return;
            _window.PreviewMouseMove -= OnMove;
            _window.MouseLeave -= OnLeave;
            Theme.Changed -= InvalidateVisual;
        };
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        var point = e.GetPosition(this);
        (_place.X, _place.Y) = (point.X, point.Y);
        if (!_lit) Fade(1);
    }

    private void OnLeave(object sender, MouseEventArgs e) => Fade(0);

    private void Fade(double to)
    {
        _lit = to > 0;
        BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(Theme.Animate ? 260 : 0)));
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (Theme.Glass is null) return;
        drawing.PushTransform(_place);
        drawing.DrawEllipse((Brush)FindResource("Glow"), null, new Point(), Reach, Reach);
        drawing.Pop();
    }
}
