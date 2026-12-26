using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Ledge.Platform;
using static Ledge.Platform.Native;
using Rect = Ledge.Platform.Native.Rect;

namespace Ledge.UI;

/// <summary>Alt+Tab. The keys arrive through the hook, so the window never needs the focus.</summary>
internal sealed class Switcher
{
    private readonly List<OpenWindow> _windows;
    private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromMilliseconds(90) };
    private SwitcherWindow? _view;
    private int _selected;

    public Switcher(List<OpenWindow> windows, int direction)
    {
        _windows = windows;
        if (windows.Count == 0) return;
        _selected = direction > 0 ? Math.Min(1, windows.Count - 1) : windows.Count - 1;
        // A quick tap goes straight to the last window, without anything flashing up.
        _delay.Tick += (_, _) => { _delay.Stop(); Show(); };
        _delay.Start();
    }

    private void Show()
    {
        _view = new SwitcherWindow(_windows, Desktop.ScreenUnderPointer());
        _view.Chosen += index =>
        {
            _selected = index;
            Commit();
        };
        _view.Show();
        _view.Select(_selected);
    }

    public void Move(int step)
    {
        if (_windows.Count == 0) return;
        _selected = (_selected + step + _windows.Count) % _windows.Count;
        _view?.Select(_selected);
    }

    public void CloseSelected()
    {
        if (_windows.Count == 0) return;
        Desktop.Close(_windows[_selected].Handle);
        _windows.RemoveAt(_selected);
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _windows.Count - 1));
        _view?.Close();
        _view = null;
        if (_windows.Count > 0) Show();
    }

    public void Commit()
    {
        Cancel();
        if (_selected < _windows.Count) Desktop.Activate(_windows[_selected].Handle);
        _windows.Clear();
    }

    public void Cancel()
    {
        _delay.Stop();
        _view?.Close();
        _view = null;
    }
}

internal sealed class SwitcherWindow : PlainWindow
{
    private const double TileWidth = 236, PreviewHeight = 132;
    private const int MostTiles = 24;

    private readonly List<(Border Frame, Border Preview, OpenWindow Window)> _tiles = [];
    private readonly List<nint> _thumbnails = [];
    private readonly Screen _screen;

    public event Action<int>? Chosen;

    protected override bool Clear => false;
    protected override string Frame => "SolidWindow";
    protected override long ExtraStyle => WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;

    public SwitcherWindow(List<OpenWindow> windows, Screen screen)
    {
        _screen = screen;
        Title = "Ledge switcher";
        Topmost = true;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;

        var perRow = Math.Max(1, (int)Math.Min(5, (screen.Bounds.Width / screen.Scale - 120) / (TileWidth + 8)));
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = Math.Min(perRow, windows.Count), Margin = new Thickness(12) };
        for (var i = 0; i < Math.Min(windows.Count, MostTiles); i++) grid.Children.Add(Tile(windows[i], i));
        Content = grid;
        ContentRendered += (_, _) => ShowPreviews();
        Closed += (_, _) => _thumbnails.ForEach(t => DwmUnregisterThumbnail(t));
    }

    private Border Tile(OpenWindow window, int index)
    {
        var title = new TextBlock { Text = window.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var icon = Icons.Get(window.App) ?? Icons.Get(window.Path);
        var head = new DockPanel { Height = 20, Margin = new Thickness(2, 0, 2, 8) };
        if (icon is not null) head.Children.Add(new Image { Source = icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) });
        head.Children.Add(title);

        // Seen until the live preview covers it, and for minimized windows, which have none.
        var preview = new Border { Height = PreviewHeight, CornerRadius = new CornerRadius(8) };
        preview.SetResourceReference(Border.BackgroundProperty, "Back");
        preview.Child = icon is null
            ? new TextBlock { Text = window.Title[..1], FontSize = 34, FontWeight = FontWeights.SemiBold, Opacity = 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            : new Image { Source = icon, Width = 40, Height = 40 };

        var frame = new Border { Width = TileWidth, Margin = new Thickness(4), Padding = new Thickness(8), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Child = new StackPanel { Children = { head, preview } } };
        frame.MouseLeftButtonUp += (_, _) => Chosen?.Invoke(index);
        _tiles.Add((frame, preview, window));
        return frame;
    }

    public void Select(int index)
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            _tiles[i].Frame.SetResourceReference(Border.BackgroundProperty, i == index ? "AccentSoft" : "Back");
            _tiles[i].Frame.SetResourceReference(Border.BorderBrushProperty, i == index ? "AccentGloss" : "Back");
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        SetWindowPos(Handle, 0, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    protected override (int X, int Y)? PlaceFor(int width, int height)
        => (_screen.Bounds.Left + (_screen.Bounds.Width - width) / 2, _screen.Bounds.Top + (_screen.Bounds.Height - height) / 2);

    private void ShowPreviews()
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        foreach (var (_, preview, window) in _tiles)
        {
            if (IsIconic(window.Handle) || DwmRegisterThumbnail(Handle, window.Handle, out var thumbnail) != 0) continue;
            _thumbnails.Add(thumbnail);
            if (DwmQueryThumbnailSourceSize(thumbnail, out var source) != 0 || source.Width <= 0 || source.Height <= 0) continue;

            var corner = preview.TranslatePoint(new System.Windows.Point(), this);
            var (width, height) = (preview.ActualWidth * scale, preview.ActualHeight * scale);
            var fit = Math.Min(width / source.Width, height / source.Height);
            var left = (int)(corner.X * scale + (width - source.Width * fit) / 2);
            var top = (int)(corner.Y * scale + (height - source.Height * fit) / 2);
            const uint destination = 1, visible = 8;
            var properties = new ThumbnailProperties
            {
                Flags = destination | visible,
                Visible = true,
                Destination = new Rect { Left = left, Top = top, Right = left + (int)(source.Width * fit), Bottom = top + (int)(source.Height * fit) },
            };
            DwmUpdateThumbnailProperties(thumbnail, ref properties);
        }
    }
}
