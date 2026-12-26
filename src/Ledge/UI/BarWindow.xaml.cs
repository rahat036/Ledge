using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Platform;
using static Ledge.Platform.Native;
using Rect = Ledge.Platform.Native.Rect;

namespace Ledge.UI;

/// <summary>The bar on one screen.</summary>
internal sealed partial class BarWindow : PlainWindow
{
    private const double Widest = 1800;
    private static readonly uint Callback = RegisterWindowMessage("Ledge.AppBar");
    private static readonly uint ExplorerStarted = RegisterWindowMessage("TaskbarCreated");

    private readonly Shell _shell;
    private bool _reserved;
    private int _lift;
    private DispatcherTimer? _gliding;
    private bool? _notice;
    private string _topic = "";

    public Screen Screen { get; }

    public BarWindow(Shell shell, Screen screen)
    {
        (_shell, Screen) = (shell, screen);
        DataContext = shell.Live;
        InitializeComponent();
        Compact(screen.Bounds.Width / screen.Scale);
        Islands.LayoutUpdated += (_, _) => LimitApps();
        PeekButton.Visibility = shell.Settings.ReplaceTaskbar ? Visibility.Visible : Visibility.Collapsed;
        shell.Live.PropertyChanged += OnLive;
        OnLive(null, new PropertyChangedEventArgs(nameof(Live.HasNotice)));
    }

    /// <summary>A narrow screen leaves out what can be seen elsewhere, so there is room for the apps and the music.</summary>
    private void Compact(double width)
    {
        if (width >= 1700) return;
        Warmth.Visibility = Visibility.Collapsed;
        MediaWords.MaxWidth = 115;
        if (width >= 1450) return;
        Trend.Visibility = Visibility.Collapsed;
        CpuIcon.Visibility = Visibility.Visible;
        Day.Visibility = Visibility.Collapsed;
        MediaWords.MaxWidth = 92;
        NowButton.MaxWidth = 170;
    }

    /// <summary>With very many apps their row scrolls, so all islands stay on the screen.</summary>
    private void LimitApps()
    {
        const double margins = 40, startButton = 68, fewest = 130;
        var others = Islands.ActualWidth - AppIsland.ActualWidth;
        var room = Math.Max(fewest, Math.Floor(Screen.Bounds.Width / Screen.Scale - margins - others - startButton));
        if (Math.Abs(AppScroll.MaxWidth - room) > 1) AppScroll.MaxWidth = room;
    }

    protected override string Frame => "ClearWindow";
    protected override long ExtraStyle => WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;

    /// <summary>Where the bar is, in the pixels of the screen.</summary>
    public static Rect Area(Screen screen, Settings settings)
    {
        int Px(double size) => (int)Math.Round(size * screen.Scale);
        var gap = Px(PanelWindow.Gap);
        var height = Px(PanelWindow.BarHeight);
        // Beside the Windows taskbar the bar keeps out of its way.
        var free = settings.ReplaceTaskbar ? screen.Bounds : screen.Work;
        var width = Math.Min(free.Width - 2 * gap, Px(Widest));
        var left = free.Left + (free.Width - width) / 2;
        var top = settings.Edge == BarEdge.Bottom ? free.Bottom - gap - height : free.Top + gap;
        return new Rect { Left = left, Top = top, Right = left + width, Bottom = top + height };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Place();
        if (_shell.Settings.ReplaceTaskbar) Reserve();
    }

    /// <summary>How much of the bar's width the islands take, in pixels.</summary>
    public int IslandWidth => (int)Math.Round(Islands.ActualWidth * Screen.Scale);

    /// <summary>Glides up by this many pixels to make room for the Windows taskbar, or back down with 0.</summary>
    public void Lift(int height)
    {
        if (_shell.Settings.Edge != BarEdge.Bottom) return;
        var (from, to) = (_lift, height);
        _gliding?.Stop();
        if (!Theme.Animate || from == to)
        {
            Settle(to);
            return;
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        _gliding = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(10) };
        _gliding.Tick += (_, _) =>
        {
            const double length = 260;
            var t = Math.Min(1, clock.Elapsed.TotalMilliseconds / length);
            if (t >= 1)
            {
                _gliding?.Stop();
                Settle(to);
                return;
            }
            _lift = (int)Math.Round(from + (to - from) * (1 - Math.Pow(1 - t, 3)));
            Place();
        };
        _gliding.Start();
    }

    private void Settle(int height)
    {
        _lift = height;
        Place();
        // The taskbar has come or gone, so the strip that belongs to the bar is asked for again.
        if (height == 0 && _reserved) Reserve();
    }

    private void Place()
    {
        var area = Area(Screen, _shell.Settings);
        area.Top -= _lift;
        area.Bottom -= _lift;
        // The margin around the islands, where their shadows fall. Clicks there go to whatever is below.
        var margin = (int)Math.Round(14 * Screen.Scale);
        area = new Rect { Left = area.Left - margin, Top = area.Top - margin, Right = area.Right + margin, Bottom = area.Bottom + margin };
        // Twice, because moving to a screen with another scale makes Windows change the size once more.
        for (var i = 0; i < 2; i++) SetWindowPos(Handle, HWND_TOPMOST, area.Left, area.Top, area.Width, area.Height, SWP_NOACTIVATE);
    }

    /// <summary>Keeps a strip of the screen free, so maximized windows end where the bar begins.</summary>
    private void Reserve()
    {
        var data = new AppBarData { Size = Marshal.SizeOf<AppBarData>(), Window = Handle, Callback = Callback };
        if (!_reserved) SHAppBarMessage(ABM_NEW, ref data);
        _reserved = true;

        const uint top = 1, bottom = 3;
        var strip = (int)Math.Round((PanelWindow.BarHeight + 2 * PanelWindow.Gap) * Screen.Scale);
        var bounds = Screen.Bounds;
        data.Edge = _shell.Settings.Edge == BarEdge.Bottom ? bottom : top;
        data.Rect = data.Edge == bottom
            ? new Rect { Left = bounds.Left, Top = bounds.Bottom - strip, Right = bounds.Right, Bottom = bounds.Bottom }
            : new Rect { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Top + strip };
        SHAppBarMessage(ABM_SETPOS, ref data);
    }

    protected override nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        // Explorer forgets reserved strips when it starts again, and shows its taskbar.
        if ((uint)message == ExplorerStarted && _shell.Settings.ReplaceTaskbar)
        {
            _reserved = false;
            _shell.ApplyTaskbar();
            Reserve();
        }
        return base.OnMessage(window, message, w, l, ref handled);
    }

    protected override void OnClosed(EventArgs e)
    {
        _shell.Live.PropertyChanged -= OnLive;
        _gliding?.Stop();
        if (_reserved)
        {
            var data = new AppBarData { Size = Marshal.SizeOf<AppBarData>(), Window = Handle };
            SHAppBarMessage(ABM_REMOVE, ref data);
        }
        base.OnClosed(e);
    }

    private void OnLive(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Live.HasNotice) when _notice != _shell.Live.HasNotice:
                _notice = _shell.Live.HasNotice;
                NowFace.SetResourceReference(Border.BackgroundProperty, _notice == true ? "AccentGloss" : "Clear");
                if (_notice == true) Motion.Pulse(NowRoot);
                break;
            // A countdown changes every second, which is no news.
            case nameof(Live.NowTitle) when (_shell.Live.HasTimer && !_shell.Live.HasNotice ? "timer" : _shell.Live.NowTitle) is var topic && topic != _topic:
                _topic = topic;
                Motion.SlideIn(NowContent);
                break;
        }
    }

    // ---- clicks

    private void OnStart(object sender, RoutedEventArgs e) => _shell.Toggle(PanelKind.Start, Screen);
    private void OnClipboard(object sender, RoutedEventArgs e) => _shell.Toggle(PanelKind.Clipboard, Screen);
    private void OnQuick(object sender, RoutedEventArgs e) => _shell.Toggle(PanelKind.Quick, Screen);
    private void OnPrevious(object sender, RoutedEventArgs e) => _ = _shell.Media.PreviousAsync();
    private void OnPlay(object sender, RoutedEventArgs e) => _ = _shell.PlayPauseAsync();
    private void OnNext(object sender, RoutedEventArgs e) => _ = _shell.Media.NextAsync();
    private void OnMedia(object sender, RoutedEventArgs e)
        => _shell.Toggle(PanelKind.Media, Screen, (int)MediaIsland.PointToScreen(new System.Windows.Point(MediaIsland.ActualWidth / 2, 0)).X);
    private void OnPeek(object sender, RoutedEventArgs e) => _shell.Peek();

    private void OnHome(object sender, RoutedEventArgs e)
    {
        _shell.Live.Notice = null;
        _shell.Toggle(PanelKind.Home, Screen);
    }

    private void OnVolumeWheel(object sender, MouseWheelEventArgs e)
    {
        if (_shell.Live.Volume is not { } volume) return;
        var level = Math.Clamp(volume.Level + (e.Delta > 0 ? 0.02f : -0.02f), 0, 1);
        _shell.Live.Volume = (level, false);
        Task.Run(() =>
        {
            Audio.Set(level);
            if (volume.Muted) Audio.SetMuted(false);
        });
    }

    private void OnAppsWheel(object sender, MouseWheelEventArgs e)
    {
        var view = (ScrollViewer)sender;
        view.ScrollToHorizontalOffset(view.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private static BarApp AppOf(object sender) => (BarApp)((FrameworkElement)sender).DataContext;

    private void OnApp(object sender, RoutedEventArgs e)
    {
        var app = AppOf(sender);
        if (!app.Several)
        {
            _shell.Press(app);
            return;
        }
        var menu = new BarMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
        AddWindows(menu, app);
        BarMenu.Prepare(this);
        menu.IsOpen = true;
    }

    private void OnAppMouse(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle) _shell.Launch(AppOf(sender).Id);
    }

    private void OnBarMenu(object sender, ContextMenuEventArgs e)
    {
        // An app has a menu of its own.
        if ((e.OriginalSource as FrameworkElement)?.DataContext is BarApp) return;
        BarMenu.Prepare(this);
        ((BarMenu)Islands.ContextMenu!).FillMain(_shell);
    }

    private void OnAppMenu(object sender, ContextMenuEventArgs e)
    {
        var app = AppOf(sender);
        var menu = (BarMenu)((FrameworkElement)sender).ContextMenu!;
        BarMenu.Prepare(this);
        menu.Items.Clear();
        AddWindows(menu, app);
        if (app.Running) menu.Items.Add(new Separator());
        menu.Add(app.Running ? "New window" : "Open", () => _shell.Launch(app.Id));
        menu.Add("Run as administrator", () => _shell.Launch(app.Id, true));
        menu.Add(app.Pinned ? "Unpin from the bar" : "Pin to the bar", () => _shell.SetPinned(app.Id, app.Name, !app.Pinned));
        if (app.Running) menu.Add(app.Several ? "Close all windows" : "Close", () => { foreach (var w in app.Windows) Desktop.Close(w.Handle); });
    }

    private static void AddWindows(BarMenu menu, BarApp app)
    {
        foreach (var window in app.Windows) menu.Add(window.Title, () => Desktop.Activate(window.Handle));
    }
}
