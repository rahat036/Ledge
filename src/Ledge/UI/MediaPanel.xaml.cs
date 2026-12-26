using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>The large player that opens from the one on the bar.</summary>
internal sealed partial class MediaPanel : PanelWindow
{
    private readonly bool _ready;

    public MediaPanel(Shell shell, Screen screen) : base(shell, screen, PanelSide.Middle, 320)
    {
        InitializeComponent();
        Volume.Value = shell.Live.VolumeLevel;
        _ready = true;
    }

    private async void OnCheck(object sender, RoutedEventArgs e)
    {
        var windows = await Task.Run(MediaWatcher.DescribeAsync);
        var sounding = await Task.Run(() => string.Join(", ", Audio.Sounding().Select(System.IO.Path.GetFileName)));
        Report.Text = $"Ledge {typeof(App).Assembly.GetName().Version?.ToString(3)}, Windows {Environment.OSVersion.Version}\nPlayers:\n{windows}\nMaking sound: {(sounding.Length > 0 ? sounding : "nothing")}\nPage: {Shell.PlayerFound}\nLast button: {Shell.Media.LastPress}";
        Report.Visibility = Visibility.Visible;
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => _ = Shell.Media.PreviousAsync();
    private void OnPlay(object sender, RoutedEventArgs e) => _ = Shell.PlayPauseAsync();
    private void OnNext(object sender, RoutedEventArgs e) => _ = Shell.Media.NextAsync();

    private void OnSeek(object sender, MouseButtonEventArgs e)
    {
        if (Shell.Live.Media is { } media) _ = Shell.Media.SeekAsync(media.Length * Seek.Value);
        // Moving the slider replaced its binding.
        Seek.SetBinding(RangeBase.ValueProperty, new Binding(nameof(Live.MediaProgress)) { Mode = BindingMode.OneWay });
    }

    private void OnVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        var level = (float)(e.NewValue / 100);
        Shell.Live.Volume = (level, false);
        Task.Run(() => { Audio.Set(level); Audio.SetMuted(false); });
    }
}
