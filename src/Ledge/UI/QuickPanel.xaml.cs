using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Ledge.Platform;
using Windows.Devices.Radios;

namespace Ledge.UI;

/// <summary>Wi-Fi, Bluetooth, sound, brightness and how busy the computer is.</summary>
internal sealed partial class QuickPanel : PanelWindow
{
    private readonly bool _ready;

    public QuickPanel(Shell shell, Screen screen) : base(shell, screen, PanelSide.Right, 380)
    {
        InitializeComponent();
        Volume.Value = shell.Live.VolumeLevel;
        Volume.IsEnabled = MixerButton.IsEnabled = shell.Live.HasVolume;
        _ready = true;
        Loaded += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var brightness = Shell.IsDemo ? 100 : await Task.Run(Brightness.Get);
        if (brightness is { } percent)
        {
            // Before it is visible, so it does not count as the user moving it.
            BrightnessSlider.Value = percent;
            BrightnessRow.Visibility = Visibility.Visible;
        }
        await ShowRadioAsync(Wifi, RadioKind.WiFi);
        await ShowRadioAsync(Bluetooth, RadioKind.Bluetooth);
    }

    private static async Task ShowRadioAsync(ToggleButton tile, RadioKind kind)
    {
        var on = await RadioSwitch.IsOnAsync(kind);
        tile.IsEnabled = on is not null;
        tile.IsChecked = on == true;
    }

    private async void OnWifi(object sender, RoutedEventArgs e) => await SwitchAsync(Wifi, RadioKind.WiFi);
    private async void OnBluetooth(object sender, RoutedEventArgs e) => await SwitchAsync(Bluetooth, RadioKind.Bluetooth);

    private static async Task SwitchAsync(ToggleButton tile, RadioKind kind)
    {
        await RadioSwitch.SetAsync(kind, tile.IsChecked == true);
        // Windows may have refused, so show what is true now.
        await ShowRadioAsync(tile, kind);
    }

    private void OnWifiMore(object sender, MouseButtonEventArgs e) => OpenWindowsSettings("network-wifi");
    private void OnBluetoothMore(object sender, MouseButtonEventArgs e) => OpenWindowsSettings("bluetooth");
    private void OnWindowsSettings(object sender, RoutedEventArgs e) => OpenWindowsSettings((string)((Button)sender).Tag);
    private void OnSettings(object sender, RoutedEventArgs e) => Shell.Toggle(PanelKind.Settings);

    private void OpenWindowsSettings(string page)
    {
        Close();
        Apps.OpenSettings(page);
    }

    private void OnTheme(object sender, RoutedEventArgs e)
    {
        Shell.Settings.Theme = Theme.IsDark ? Core.ThemeChoice.Light : Core.ThemeChoice.Dark;
        Theme.Apply(Shell.Settings);
        Shell.SaveSettings();
    }

    private async void OnScreenshot(object sender, RoutedEventArgs e)
    {
        Close();
        // Or this panel would be in the picture.
        await Task.Delay(250);
        Apps.OpenSnip();
    }

    private void OnVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        var level = (float)(e.NewValue / 100);
        Shell.Live.Volume = (level, false);
        Task.Run(() => { Audio.Set(level); Audio.SetMuted(false); });
    }

    private void OnMute(object sender, RoutedEventArgs e)
    {
        if (Shell.Live.Volume is not { } volume) return;
        Shell.Live.Volume = (volume.Level, !volume.Muted);
        Task.Run(() => Audio.SetMuted(!volume.Muted));
    }

    private void OnBrightness(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (BrightnessRow.IsVisible && !Shell.IsDemo) Task.Run(() => Brightness.Set((int)e.NewValue));
    }

    private async void OnMixer(object sender, RoutedEventArgs e)
    {
        var open = Mixer.Visibility != Visibility.Visible;
        MixerIcon.Kind = open ? "up" : "right";
        Mixer.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) return;
        Mixer.Children.Clear();
        var apps = await Task.Run(Audio.Mixer);
        if (apps.Count == 0) Mixer.Children.Add(new TextBlock { Text = "No app is playing sound", Style = (Style)FindResource("QuietText"), Margin = new Thickness(0, 4, 0, 4) });
        foreach (var app in apps)
        {
            var name = new TextBlock { Text = app.Name, Style = (Style)FindResource("QuietText"), Width = 110, VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider { Maximum = 100, Value = app.Level * 100, VerticalAlignment = VerticalAlignment.Center };
            slider.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, $"Volume of {app.Name}");
            slider.ValueChanged += (_, change) => Task.Run(() => Audio.SetApp(app.Process, (float)(change.NewValue / 100)));
            Mixer.Children.Add(new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { name, slider } });
        }
    }
}
