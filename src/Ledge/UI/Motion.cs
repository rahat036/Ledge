using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Ledge.UI;

/// <summary>
/// All movement, as properties to put on an element. It only ever runs for a moment after something happened,
/// so the computer has nothing to do while nothing changes. Everything stands still when Theme.Animate is false.
/// </summary>
internal static class Motion
{
    private static DependencyProperty Register<T>(string name, T none, PropertyChangedCallback changed) => DependencyProperty.RegisterAttached(name, typeof(T), typeof(Motion), new PropertyMetadata(none, changed));

    public static DoubleAnimation Move(double? from, double to, int milliseconds, bool spring = false, int delay = 0) => new()
    {
        From = from,
        To = to,
        Duration = TimeSpan.FromMilliseconds(milliseconds),
        BeginTime = TimeSpan.FromMilliseconds(delay),
        EasingFunction = spring ? new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } : new CubicEase { EasingMode = EasingMode.EaseOut },
    };

    private static ButtonBase? ButtonAround(DependencyObject? at)
    {
        while (at is not null and not ButtonBase) at = VisualTreeHelper.GetParent(at);
        return at as ButtonBase;
    }

    // ---- Lift: an icon grows when the pointer is on its button and gives way when it is pressed

    public static readonly DependencyProperty LiftProperty = Register("Lift", 0.0, OnLift);
    public static double GetLift(DependencyObject target) => (double)target.GetValue(LiftProperty);
    public static void SetLift(DependencyObject target, double value) => target.SetValue(LiftProperty, value);

    private static void OnLift(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not FrameworkElement element) return;
        var lift = (double)e.NewValue;
        var scale = new ScaleTransform(1, 1);
        var turn = new RotateTransform();
        element.RenderTransform = new TransformGroup { Children = { scale, turn } };
        element.RenderTransformOrigin = new Point(0.5, 0.6);
        ButtonBase? button = null;

        void Size(double size, bool spring)
        {
            if (!Theme.Animate) return;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Move(null, size, spring ? 260 : 130, spring));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Move(null, size, spring ? 260 : 130, spring));
        }
        element.Loaded += (_, _) =>
        {
            if (button is not null || (button = ButtonAround(element)) is null) return;
            button.MouseEnter += (_, _) =>
            {
                Size(lift, true);
                if (Theme.Animate) turn.BeginAnimation(RotateTransform.AngleProperty, Wiggle(9));
            };
            button.MouseLeave += (_, _) => Size(1, false);
            button.PreviewMouseLeftButtonDown += (_, _) => Size(0.85, false);
            button.PreviewMouseLeftButtonUp += (_, _) => Size(lift, true);
        };
    }

    private static DoubleAnimationUsingKeyFrames Wiggle(double angle)
    {
        var keys = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(420) };
        foreach (var (at, value) in new[] { (0.0, 0.0), (0.25, -angle), (0.55, angle * 0.7), (0.8, -angle * 0.3), (1, 0) })
            keys.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromPercent(at), new SineEase { EasingMode = EasingMode.EaseInOut }));
        return keys;
    }

    // ---- Float: an island rises towards the pointer. The number is its turn when the bar comes in

    public static readonly DependencyProperty FloatProperty = Register("Float", -1, OnFloat);
    public static int GetFloat(DependencyObject target) => (int)target.GetValue(FloatProperty);
    public static void SetFloat(DependencyObject target, int value) => target.SetValue(FloatProperty, value);

    private static void OnFloat(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not FrameworkElement element) return;
        var turn = (int)e.NewValue;
        var scale = new ScaleTransform(1, 1);
        var move = new TranslateTransform();
        element.RenderTransform = new TransformGroup { Children = { scale, move } };
        element.RenderTransformOrigin = new Point(0.5, 0.5);

        void To(double size, double y, bool spring)
        {
            if (!Theme.Animate) return;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Move(null, size, 300, spring));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Move(null, size, 300, spring));
            move.BeginAnimation(TranslateTransform.YProperty, Move(null, y, 300, spring));
        }
        element.MouseEnter += (_, _) => To(1.025, -3, true);
        element.MouseLeave += (_, _) => To(1, 0, false);
        var first = true;
        element.Loaded += (_, _) =>
        {
            if (!first) return;
            first = false;
            Enter(element, move, turn * 70, 70, 460);
        };
    }

    // ---- Cascade: the parts of a panel come in one after the other

    public static readonly DependencyProperty CascadeProperty = Register("Cascade", false, OnCascade);
    public static bool GetCascade(DependencyObject target) => (bool)target.GetValue(CascadeProperty);
    public static void SetCascade(DependencyObject target, bool value) => target.SetValue(CascadeProperty, value);

    private static void OnCascade(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not Panel panel) return;
        const int most = 12;
        RoutedEventHandler? once = null;
        once = (_, _) =>
        {
            panel.Loaded -= once;
            var turn = 0;
            foreach (var child in panel.Children.OfType<FrameworkElement>().Where(c => c.Visibility == Visibility.Visible))
            {
                var move = new TranslateTransform();
                child.RenderTransform = move;
                Enter(child, move, 40 + Math.Min(turn++, most) * 38, 24, 340);
            }
        };
        panel.Loaded += once;
    }

    /// <summary>Comes up from below while it fades in. It is invisible until its turn.</summary>
    private static void Enter(FrameworkElement element, TranslateTransform move, int delay, double from, int milliseconds)
    {
        if (!Theme.Animate) return;
        DoubleAnimationUsingKeyFrames Keys(double start, double end, IEasingFunction ease) => new()
        {
            FillBehavior = FillBehavior.Stop,
            KeyFrames =
            {
                new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))),
                new EasingDoubleKeyFrame(end, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + milliseconds)), ease),
            },
        };
        element.BeginAnimation(UIElement.OpacityProperty, Keys(0, 1, new CubicEase()));
        move.BeginAnimation(TranslateTransform.YProperty, Keys(from, 0, new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut }));
    }

    // ---- Swap: a text that changes slides in

    public static readonly DependencyProperty SwapProperty = Register("Swap", false, OnSwap);
    public static bool GetSwap(DependencyObject target) => (bool)target.GetValue(SwapProperty);
    public static void SetSwap(DependencyObject target, bool value) => target.SetValue(SwapProperty, value);

    private static void OnSwap(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not TextBlock text) return;
        var watch = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        text.RenderTransform = new TranslateTransform();
        void Changed(object? sender, EventArgs args) => SlideIn(text);
        text.Loaded += (_, _) => { watch.RemoveValueChanged(text, Changed); watch.AddValueChanged(text, Changed); };
        text.Unloaded += (_, _) => watch.RemoveValueChanged(text, Changed);
    }

    public static void SlideIn(FrameworkElement element)
    {
        if (!Theme.Animate) return;
        if (element.RenderTransform is not TranslateTransform { IsFrozen: false } move) element.RenderTransform = move = new TranslateTransform();
        move.BeginAnimation(TranslateTransform.YProperty, Move(14, 0, 320, true));
        element.BeginAnimation(UIElement.OpacityProperty, Move(0, 1, 240));
    }

    /// <summary>Asks for attention without moving anything else.</summary>
    public static void Pulse(FrameworkElement element)
    {
        if (!Theme.Animate) return;
        var scale = new ScaleTransform(1, 1);
        element.RenderTransform = scale;
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        var beat = new DoubleAnimation(1, 1.07, TimeSpan.FromMilliseconds(240)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(4), EasingFunction = new SineEase() };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, beat);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, beat);
    }

    // ---- Dock: icons in a row swell around the pointer, hop when clicked and pop in when they are new

    public static readonly DependencyProperty DockProperty = Register("Dock", false, OnDock);
    public static bool GetDock(DependencyObject target) => (bool)target.GetValue(DockProperty);
    public static void SetDock(DependencyObject target, bool value) => target.SetValue(DockProperty, value);

    private static readonly ConditionalWeakTable<ItemsControl, Wave> Waves = [];

    private static void OnDock(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not FrameworkElement icon) return;
        Wave? wave = null;
        icon.Loaded += (_, _) =>
        {
            DependencyObject? at = icon;
            while (at is not null and not ItemsControl) at = VisualTreeHelper.GetParent(at);
            if (at is not ItemsControl row || wave is not null) return;
            wave = Waves.GetValue(row, r => new Wave(r));
            wave.Add(icon);
        };
        icon.Unloaded += (_, _) =>
        {
            wave?.Remove(icon);
            wave = null;
        };
    }

    private sealed class Wave
    {
        private const double Reach = 95, Growth = 0.32;

        private sealed class Item(FrameworkElement icon)
        {
            public readonly FrameworkElement Icon = icon;
            public readonly ScaleTransform Scale = new(1, 1);
            public readonly TranslateTransform Rise = new(), Hop = new();
            public double Size = 1;
        }

        private readonly List<Item> _items = [];
        private readonly ItemsControl _row;
        private readonly Stopwatch _clock = new();
        private double? _pointer;
        private bool _running;

        public Wave(ItemsControl row)
        {
            _row = row;
            row.PreviewMouseMove += (_, e) => { _pointer = e.GetPosition(row).X; Run(); };
            row.MouseLeave += (_, _) => { _pointer = null; Run(); };
        }

        public void Add(FrameworkElement icon)
        {
            var item = new Item(icon);
            icon.RenderTransform = new TransformGroup { Children = { item.Scale, item.Rise, item.Hop } };
            icon.RenderTransformOrigin = new Point(0.5, 0.9);
            if (ButtonAround(icon) is { } button) button.PreviewMouseLeftButtonUp += (_, _) => Hop(item);
            _items.Add(item);
            if (!Theme.Animate) return;
            item.Size = 0;
            Apply(item);
            Run();
        }

        public void Remove(FrameworkElement icon) => _items.RemoveAll(i => i.Icon == icon);

        private static void Hop(Item item)
        {
            if (!Theme.Animate) return;
            var keys = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(620) };
            foreach (var (at, y, up) in new[] { (0.22, -11.0, true), (0.48, 0, false), (0.66, -5, true), (0.84, 0, false), (0.92, -1.5, true), (1, 0, false) })
                keys.KeyFrames.Add(new EasingDoubleKeyFrame(y, KeyTime.FromPercent(at), new QuadraticEase { EasingMode = up ? EasingMode.EaseOut : EasingMode.EaseIn }));
            item.Hop.BeginAnimation(TranslateTransform.YProperty, keys);
        }

        private void Run()
        {
            if (_running || !Theme.Animate) return;
            _running = true;
            _clock.Restart();
            CompositionTarget.Rendering += Step;
        }

        private void Step(object? sender, EventArgs e)
        {
            // The same speed on every screen, whatever its refresh rate.
            var part = 1 - Math.Exp(-Math.Min(0.1, _clock.Elapsed.TotalSeconds) * 16);
            _clock.Restart();
            var moving = false;
            foreach (var item in _items)
            {
                var target = 1.0;
                if (_pointer is { } x && item.Icon.Parent is FrameworkElement cell && cell.IsDescendantOf(_row))
                {
                    var distance = Math.Abs(x - cell.TranslatePoint(new Point(cell.ActualWidth / 2, 0), _row).X);
                    if (distance < Reach) target += Growth * (0.5 + 0.5 * Math.Cos(Math.PI * distance / Reach));
                }
                item.Size += (target - item.Size) * part;
                if (Math.Abs(target - item.Size) < 0.003) item.Size = target;
                else moving = true;
                Apply(item);
            }
            if (moving) return;
            _running = false;
            CompositionTarget.Rendering -= Step;
        }

        private static void Apply(Item item)
        {
            item.Scale.ScaleX = item.Scale.ScaleY = item.Size;
            item.Rise.Y = -Math.Max(0, item.Size - 1) * 4;
        }
    }
}

/// <summary>A ring that spreads from where the user clicked.</summary>
internal sealed class RippleLayer : FrameworkElement
{
    private static readonly DependencyProperty SpreadProperty = DependencyProperty.Register("Spread", typeof(double), typeof(RippleLayer), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(double), typeof(RippleLayer), new PropertyMetadata(0.0));
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    private Window? _window;
    private Point _at;

    public RippleLayer()
    {
        IsHitTestVisible = false;
        SizeChanged += (_, e) =>
        {
            var radius = Math.Min(Radius, Math.Min(e.NewSize.Width, e.NewSize.Height) / 2);
            Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
        };
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null) _window.PreviewMouseLeftButtonDown += OnDown;
        };
        Unloaded += (_, _) => { if (_window is not null) _window.PreviewMouseLeftButtonDown -= OnDown; };
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        var point = e.GetPosition(this);
        if (!Theme.Animate || !new Rect(RenderSize).Contains(point)) return;
        _at = point;
        BeginAnimation(SpreadProperty, Motion.Move(0, 1, 620));
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var spread = (double)GetValue(SpreadProperty);
        if (spread >= 1) return;
        drawing.PushOpacity((1 - spread) * 0.5);
        drawing.DrawEllipse((Brush)FindResource("Accent"), null, _at, 12 + 150 * spread, 12 + 150 * spread);
        drawing.Pop();
    }
}

/// <summary>Bars that dance while music plays, and rest while it does not.</summary>
internal sealed class Beat : FrameworkElement
{
    private const int Bars = 4;
    private static readonly DependencyProperty PhaseProperty = DependencyProperty.Register("Phase", typeof(double), typeof(Beat), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PlayingProperty = DependencyProperty.Register(nameof(Playing), typeof(bool), typeof(Beat), new PropertyMetadata(false, (d, _) => ((Beat)d).Update()));
    public bool Playing { get => (bool)GetValue(PlayingProperty); set => SetValue(PlayingProperty, value); }

    public Beat() => IsVisibleChanged += (_, _) => Update();

    private void Update()
    {
        if (!Playing || !IsVisible || !Theme.Animate)
        {
            BeginAnimation(PhaseProperty, null);
            return;
        }
        var run = new DoubleAnimation(0, 2 * Math.PI, TimeSpan.FromSeconds(3.2)) { RepeatBehavior = RepeatBehavior.Forever };
        // It runs for as long as the music does, so it makes do with few pictures a second.
        Timeline.SetDesiredFrameRate(run, 18);
        BeginAnimation(PhaseProperty, run);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var phase = (double)GetValue(PhaseProperty);
        var brush = (Brush)FindResource("Accent");
        var width = ActualWidth / (Bars * 2 - 1);
        for (var i = 0; i < Bars; i++)
        {
            // Whole numbers, so the end of a round meets its start.
            var wave = Math.Abs(Math.Sin(phase * (2 + i % 3) + i * 1.3)) * 0.6 + Math.Abs(Math.Sin(phase * 5 + i * 2.1)) * 0.4;
            var height = ActualHeight * (0.22 + 0.78 * wave);
            drawing.DrawRoundedRectangle(brush, null, new Rect(i * width * 2, (ActualHeight - height) / 2, width, height), width / 2, width / 2);
        }
    }
}
