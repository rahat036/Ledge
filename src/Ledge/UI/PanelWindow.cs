using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Ledge.Core;
using Ledge.Platform;
using static Ledge.Platform.Native;

namespace Ledge.UI;

internal enum PanelSide { Left, Middle, Right }

/// <summary>What all windows of Ledge share: no frame, rounded by Windows, not on any taskbar.</summary>
internal abstract class PlainWindow : Window
{
    protected PlainWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        AllowsTransparency = Clear;
        if (Clear) Background = Brushes.Transparent;
        else SetResourceReference(BackgroundProperty, "Surface");
        SetResourceReference(ForegroundProperty, "Text");
        SetResourceReference(FontFamilyProperty, "Font");
        SetResourceReference(TemplateProperty, Frame);
        FontSize = 13;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
    }

    protected nint Handle { get; private set; }

    /// <summary>The whole island, glass and shadow included.</summary>
    protected FrameworkElement? Root => VisualTreeHelper.GetChildrenCount(this) == 0 ? null : VisualTreeHelper.GetChild(this, 0) as FrameworkElement;

    /// <summary>Grows into place with a little spring.</summary>
    protected void PopIn(double from = 0)
    {
        if (!Theme.Animate || Root is not { } root) return;
        var scale = new ScaleTransform(1, 1);
        var move = new TranslateTransform();
        root.RenderTransform = new TransformGroup { Children = { scale, move } };
        root.RenderTransformOrigin = new System.Windows.Point(0.5, from >= 0 ? 1 : 0);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.Move(0.93, 1, 320, true));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Motion.Move(0.93, 1, 320, true));
        move.BeginAnimation(TranslateTransform.YProperty, Motion.Move(from, 0, 320, true));
        root.BeginAnimation(OpacityProperty, Motion.Move(0, 1, 180));
    }

    /// <summary>Room for the shadow around a panel.</summary>
    public const double Shadow = 24;

    /// <summary>Whether the window has no shape of its own and only its islands are seen.</summary>
    protected virtual bool Clear => true;
    protected virtual string Frame => "IslandWindow";

    /// <summary>Extra window styles, such as "never takes the focus".</summary>
    protected virtual long ExtraStyle => WS_EX_TOOLWINDOW;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        SetWindowLong(Handle, GWL_EXSTYLE, GetWindowLong(Handle, GWL_EXSTYLE) | (nint)ExtraStyle);
        HwndSource.FromHwnd(Handle)!.AddHook(OnMessage);
        if (Clear) return;
        var round = 2;
        DwmSetWindowAttribute(Handle, DWMWA_CORNERS, ref round, 4);
        var line = Theme.Outline;
        var border = line.R | line.G << 8 | line.B << 16;
        DwmSetWindowAttribute(Handle, DWMWA_BORDER, ref border, 4);
    }

    /// <summary>Where the window belongs when it has this size, in pixels. Null leaves that to Windows.</summary>
    protected virtual (int X, int Y)? PlaceFor(int width, int height) => null;

    /// <summary>
    /// The size of a panel follows from its content, and its place from its size. Correcting the place
    /// while Windows applies the size means the window is never seen anywhere else.
    /// </summary>
    protected virtual nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message != WM_WINDOWPOSCHANGING) return 0;
        var position = Marshal.PtrToStructure<WindowPosition>(l);
        if ((position.Flags & SWP_NOSIZE) != 0)
        {
            GetWindowRect(window, out var now);
            (position.Width, position.Height) = (now.Width, now.Height);
        }
        if (PlaceFor(position.Width, position.Height) is not { } place) return 0;
        (position.X, position.Y) = place;
        position.Flags &= ~SWP_NOMOVE;
        Marshal.StructureToPtr(position, l, false);
        return 0;
    }
}

/// <summary>A window that opens next to the bar and closes when something else gets the focus.</summary>
internal abstract class PanelWindow : PlainWindow
{
    /// <summary>Between the bar and the edge of the screen, and between the bar and a panel.</summary>
    public const double Gap = 8;
    public const double BarHeight = 48;

    private readonly PanelSide _side;
    private readonly Screen _screen;
    private readonly int? _middle;
    private bool _closing, _fading, _faded;

    protected Shell Shell { get; }

    protected PanelWindow(Shell shell, Screen screen, PanelSide side, double width)
    {
        (Shell, _screen, _side) = (shell, screen, side);
        _middle = shell.PanelMiddle;
        DataContext = shell.Live;
        Topmost = true;
        Width = width + 2 * Shadow;
        SizeToContent = SizeToContent.Height;
        Loaded += (_, _) => PopIn(shell.Settings.Edge == BarEdge.Bottom ? 40 : -40);
        Deactivated += (_, _) => { if (!_closing) Close(); };
        Closing += (_, _) => _closing = true;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // On the right screen before the first layout, so everything is measured with its scale.
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    protected override (int X, int Y)? PlaceFor(int width, int height)
    {
        var gap = (int)(Gap * _screen.Scale);
        // The shadow is part of the window but not of what is lined up.
        var shadow = (int)(Shadow * _screen.Scale);
        var bar = Shell.IslandArea(_screen);
        var middle = _middle ?? (bar.Left + bar.Right) / 2;
        var x = _side switch
        {
            PanelSide.Left => bar.Left - shadow,
            PanelSide.Right => bar.Right - width + shadow,
            _ => middle - width / 2,
        };
        var y = Shell.Settings.Edge == BarEdge.Bottom ? bar.Top - gap - height + shadow : bar.Bottom + gap - shadow;
        return (Math.Clamp(x, _screen.Bounds.Left - shadow, Math.Max(_screen.Bounds.Left - shadow, _screen.Bounds.Right + shadow - width)), Math.Max(_screen.Bounds.Top - shadow, y));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_faded || e.Cancel || !Theme.Animate || !IsLoaded || Root is not { } root) return;
        // Asked twice, for example by a click that also takes the focus away: the first goodbye goes on.
        e.Cancel = true;
        if (_fading) return;
        _fading = true;
        IsHitTestVisible = false;
        var time = TimeSpan.FromMilliseconds(130);
        var fade = new DoubleAnimation(0, time);
        fade.Completed += (_, _) =>
        {
            _faded = true;
            Close();
        };
        var move = new TranslateTransform();
        root.RenderTransform = move;
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Shell.Settings.Edge == BarEdge.Bottom ? 14 : -14, time));
        root.BeginAnimation(OpacityProperty, fade);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape || e.Handled) return;
        e.Handled = true;
        Close();
    }
}
