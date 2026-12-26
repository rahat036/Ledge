using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>A normal window in the middle of the screen: it stays open while the user tries things out.</summary>
internal class CenteredWindow : PlainWindow
{
    protected CenteredWindow(string title, double width)
    {
        Title = title;
        Width = width + 2 * Shadow;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        MouseLeftButtonDown += (_, _) => DragMove();
        Loaded += (_, _) => PopIn();
    }
}

internal sealed class SettingsWindow : CenteredWindow
{
    private readonly Shell _shell;
    private readonly StackPanel _page = new() { Margin = new Thickness(24, 4, 20, 8) };
    private Settings Settings => _shell.Settings;

    public SettingsWindow(Shell shell) : base("Ledge settings", 520)
    {
        _shell = shell;
        var close = new Button { Content = new Icon { Kind = "close", Size = 16 }, ToolTip = "Close" };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        var title = new TextBlock { Text = "Settings", FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var head = new DockPanel { Margin = new Thickness(24, 18, 16, 8), Children = { close, title } };
        DockPanel.SetDock(head, Dock.Top);
        var quit = new Button { Content = "Quit Ledge", Style = (Style)FindResource("Soft") };
        quit.Click += (_, _) => Application.Current.Shutdown();
        var restart = new Button { Content = "Restart", Style = (Style)FindResource("Soft") };
        restart.Click += (_, _) => _shell.Restart();
        var actions = new Row { Gap = 8, Children = { restart, quit } };
        DockPanel.SetDock(actions, Dock.Right);
        // Outside the part that scrolls, so it is always in sight.
        var foot = new DockPanel { Margin = new Thickness(24, 12, 20, 18), Children = { actions, new TextBlock { Text = $"Ledge {typeof(App).Assembly.GetName().Version?.ToString(3)}", Style = (Style)FindResource("QuietText"), VerticalAlignment = VerticalAlignment.Center } } };
        DockPanel.SetDock(foot, Dock.Bottom);
        Content = new DockPanel { Children = { head, foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 250), Content = _page } } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Fill();
        Motion.SetCascade(_page, true);
    }

    private void Fill()
    {
        _page.Children.Clear();

        Heading("Windows");
        Switch("Replace the Windows taskbar", "Hides it while Ledge runs. It comes back when Ledge ends, even after a crash.", Settings.ReplaceTaskbar, on =>
        {
            Settings.ReplaceTaskbar = on;
            _shell.ApplyTaskbar();
            _shell.RebuildBars();
        });
        Switch("Start with Windows", null, _shell.StartsWithWindows, on => _shell.StartsWithWindows = on);

        Heading("Keys");
        Shortcut("Win opens Start and search", "Win+1 to Win+9 open the apps on the bar", Settings.TakeWinKey, on => Settings.TakeWinKey = on);
        Shortcut("Win+V opens the clipboard", null, Settings.TakeWinV, on => Settings.TakeWinV = on);
        Shortcut("Win+A opens quick settings", null, Settings.TakeWinA, on => Settings.TakeWinA = on);
        Shortcut("Alt+Tab switches windows", null, Settings.TakeAltTab, on => Settings.TakeAltTab = on);

        Heading("Look");
        Choice("Theme", Enum.GetNames<ThemeChoice>(), Settings.Theme.ToString(), v => { Settings.Theme = Enum.Parse<ThemeChoice>(v); Theme.Apply(Settings); });
        Choice("Surface", ["Glass", "Plain"], Settings.Glass ? "Glass" : "Plain", v => { Settings.Glass = v == "Glass"; Theme.Apply(Settings); });
        Accents();
        Switch("Animations", SystemParameters.ClientAreaAnimation ? null : "Animation effects are off in Windows, so nothing moves here either.", Settings.Animate, on => { Settings.Animate = on; Theme.Apply(Settings); });
        Choice("Bar at the", Enum.GetNames<BarEdge>(), Settings.Edge.ToString(), v => { Settings.Edge = Enum.Parse<BarEdge>(v); _shell.RebuildBars(); });
        Switch("Bar on every screen", null, Settings.EveryScreen, on => { Settings.EveryScreen = on; _shell.RebuildBars(); });
        Switch("Processor and memory on the bar", null, Settings.ShowStats, on => { Settings.ShowStats = on; _shell.Live.RaiseSettings(); });

        Heading("Weather");
        PlaceRow();
        Choice("Degrees", ["Celsius", "Fahrenheit"], Settings.Fahrenheit ? "Fahrenheit" : "Celsius", v => { Settings.Fahrenheit = v == "Fahrenheit"; _shell.Live.RaiseSettings(); });

        Heading("Clipboard and search");
        Switch("Remember what I copy", "Kept on this computer and encrypted. What password managers mark as private is left out.", Settings.KeepClipboard, on =>
        {
            Settings.KeepClipboard = _shell.Clipboard.Enabled = on;
        });
        Choice("Web search", [.. Intents.Engines.Keys], Settings.SearchEngine, v => Settings.SearchEngine = v);

        Heading("AI");
        AiPart();

        Heading("About");
        _page.Children.Add(AboutWindow.Developer(this));
        _page.Children.Add(new TextBlock { Text = "MIT licence · Weather by Open-Meteo (CC BY 4.0)", Style = (Style)FindResource("QuietText"), Margin = new Thickness(0, 12, 0, 12) });
        var folder = new Button { Content = "Open data folder", Style = (Style)FindResource("Soft") };
        folder.Click += (_, _) =>
        {
            Directory.CreateDirectory(AppFolders.Data);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppFolders.Data}\"") { UseShellExecute = true })?.Dispose();
        };
        folder.HorizontalAlignment = HorizontalAlignment.Left;
        _page.Children.Add(folder);
    }

    /// <summary>Off until the user turns it on, and what that means is said before anything is downloaded.</summary>
    private void AiPart()
    {
        var ai = _shell.Ai;
        var part = new StackPanel();
        _page.Children.Add(part);

        TextBlock Text(string text, bool quiet = true)
        {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            if (quiet) block.Style = (Style)FindResource("QuietText");
            part.Children.Add(block);
            return block;
        }
        Button Act(string text, string style, Action act)
        {
            var button = new Button { Content = text, Style = (Style)FindResource(style) };
            button.Click += (_, _) => act();
            return button;
        }

        void Show()
        {
            part.Children.Clear();
            var row = new Row { Gap = 8, Margin = new Thickness(0, 10, 0, 4) };
            switch (ai.State)
            {
                case Ledge.Ai.AiState.Off when ai.IsInstalled:
                    Text("AI is off.", false);
                    row.Children.Add(Act("Turn on AI", "Primary", () => _ = ai.TurnOnAsync()));
                    row.Children.Add(Act("Delete the models", "Soft", () => { ai.Remove(); Show(); }));
                    break;
                case Ledge.Ai.AiState.Off:
                    Text("Ask Ledge in your own words", false);
                    Text($"It runs on this computer with Microsoft Foundry Local, and what you write stays here. The model ({Ledge.Ai.AiModels.Commands.Name}) is downloaded once from Microsoft and takes {Ledge.Ai.Ai.Size(Ledge.Ai.AiModels.Commands.Megabytes)} on the disk. You can delete it again at any time.");
                    row.Children.Add(Act("Download and turn on AI", "Primary", () => _ = ai.TurnOnAsync()));
                    break;
                case Ledge.Ai.AiState.Downloading:
                    var bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 10, 0, 0) };
                    bar.SetBinding(System.Windows.Controls.Primitives.RangeBase.ValueProperty, new Binding(nameof(ai.Progress)) { Source = ai, Mode = BindingMode.OneWay });
                    var percent = Text("");
                    percent.SetBinding(TextBlock.TextProperty, new Binding(nameof(ai.Progress)) { Source = ai, Mode = BindingMode.OneWay, StringFormat = "{0:P0}" });
                    part.Children.Add(bar);
                    row.Children.Add(Act("Stop", "Soft", ai.StopDownload));
                    break;
                default:
                    Text("AI is on. Type a sentence into Start, for example “remind me to call Anna tomorrow at 3”.", false);
                    if (!ai.IsReadyForTexts)
                    {
                        Text($"Summarise, translate and correct texts you copied: this needs a second model, another {Ledge.Ai.Ai.Size(Ledge.Ai.AiModels.Texts.Megabytes)}.").Margin = new Thickness(0, 8, 0, 0);
                        row.Children.Add(Act("Add help with texts", "Soft", () => _ = ai.AddTextsAsync()));
                    }
                    else
                    {
                    var languages = new Row { Gap = 6 };
                    foreach (var language in Ledge.Ai.TextWork.Languages)
                    {
                        var button = new RadioButton { Content = language, GroupName = "Language", IsChecked = Settings.TranslateTo == language, Style = (Style)FindResource("Choice") };
                        button.Checked += (_, _) => { Settings.TranslateTo = language; _shell.SaveSettings(); };
                        languages.Children.Add(button);
                    }
                    Text("Translate copied texts into").Margin = new Thickness(0, 10, 0, 4);
                    part.Children.Add(languages);
                    }
                    row.Children.Add(Act("Turn off AI", "Soft", () => { ai.Use(false); _shell.SaveSettings(); }));
                    row.Children.Add(Act("Delete the models", "Soft", () => { ai.Remove(); _shell.SaveSettings(); Show(); }));
                    break;
            }
            var status = Text("");
            status.SetBinding(TextBlock.TextProperty, new Binding(nameof(ai.Status)) { Source = ai, Mode = BindingMode.OneWay });
            if (ai.Status == Ledge.Ai.Ai.NeedsRuntime) row.Children.Add(Act("Microsoft's page", "Soft", () => Apps.Open(Ledge.Ai.AiFiles.RuntimePage)));
            part.Children.Add(row);
        }

        void OnChange(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ai.State) || (e.PropertyName == nameof(ai.Status) && ai.State == Ledge.Ai.AiState.Off)) Show();
            if (e.PropertyName == nameof(ai.State)) _shell.SaveSettings();
        }
        ai.PropertyChanged += OnChange;
        Closed += (_, _) => ai.PropertyChanged -= OnChange;
        Show();
    }

    private void Heading(string text)
    {
        var heading = new TextBlock { Text = text, Style = (Style)FindResource("Heading"), Margin = new Thickness(0, _page.Children.Count == 0 ? 0 : 20, 0, 4) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "Quiet");
        _page.Children.Add(heading);
    }

    private void Switch(string text, string? detail, bool on, Action<bool> set)
    {
        var words = new StackPanel { Children = { new TextBlock { Text = text } } };
        if (detail is not null) words.Children.Add(new TextBlock { Text = detail, Style = (Style)FindResource("QuietText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        var box = new CheckBox { Content = words, IsChecked = on };
        box.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, text);
        box.Click += (_, _) =>
        {
            set(box.IsChecked == true);
            _shell.SaveSettings();
        };
        _page.Children.Add(box);
    }

    private void Shortcut(string text, string? detail, bool on, Action<bool> set) => Switch(text, detail, on, value =>
    {
        set(value);
        _shell.ApplyKeys();
    });

    private void Choice(string text, string[] choices, string current, Action<string> set)
    {
        var row = new Row { Gap = 6 };
        foreach (var choice in choices)
        {
            var button = new RadioButton { Content = choice, IsChecked = choice == current, Style = (Style)FindResource("Choice") };
            button.Checked += (_, _) =>
            {
                set(choice);
                _shell.SaveSettings();
            };
            row.Children.Add(button);
        }
        Line(text, row);
    }

    private void Line(string text, UIElement right)
    {
        DockPanel.SetDock(right, Dock.Right);
        _page.Children.Add(new DockPanel { Margin = new Thickness(0, 6, 0, 6), Children = { right, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } });
    }

    private void Accents()
    {
        var row = new Row { Gap = 8 };
        foreach (var name in Theme.Accents.Keys.Prepend("Wallpaper").Append("Windows"))
        {
            var chosen = Settings.AccentColor == name;
            var face = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(chosen ? 3 : 0) };
            face.SetResourceReference(Border.BorderBrushProperty, "Text");
            if (Theme.Accents.TryGetValue(name, out var color)) face.Background = new SolidColorBrush(Theme.Parse(color));
            else
            {
                face.SetResourceReference(Border.BackgroundProperty, "Raised");
                face.Child = new Icon { Kind = name == "Wallpaper" ? "image" : "app", Size = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            var button = new Button { Content = face, Padding = new Thickness(3), ToolTip = name switch { "Windows" => "Like Windows", "Wallpaper" => "From the wallpaper", _ => name } };
            button.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, name);
            button.Click += (_, _) =>
            {
                Settings.AccentColor = name;
                Theme.Apply(Settings);
                _shell.SaveSettings();
                Fill();
            };
            row.Children.Add(button);
        }
        Line("Accent", row);
    }

    private void PlaceRow()
    {
        var box = new TextBox { Tag = "Type a town and press Enter", Text = Settings.Place?.Name ?? "" };
        box.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, "Place for the weather");
        var found = new StackPanel();
        box.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            found.Children.Clear();
            try
            {
                var places = await _shell.Weather.FindPlacesAsync(box.Text);
                if (places.Count == 0) found.Children.Add(Note("No place with that name"));
                foreach (var place in places)
                {
                    var button = new Button { Content = place.Name, HorizontalContentAlignment = HorizontalAlignment.Left };
                    button.Click += (_, _) =>
                    {
                        Settings.Place = place;
                        _shell.SaveSettings();
                        _ = _shell.RefreshWeatherAsync();
                        box.Text = place.Name;
                        found.Children.Clear();
                    };
                    found.Children.Add(button);
                }
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                found.Children.Add(Note("The weather service cannot be reached"));
            }
        };
        _page.Children.Add(box);
        _page.Children.Add(found);
    }

    private TextBlock Note(string text) => new() { Text = text, Style = (Style)FindResource("QuietText"), Margin = new Thickness(10, 6, 0, 6) };
}

/// <summary>Shown once. Nothing about Windows changes before the user has chosen.</summary>
internal sealed class WelcomeWindow : CenteredWindow
{
    public WelcomeWindow(Shell shell) : base("Welcome to Ledge", 480)
    {
        Topmost = true;
        var mark = new Logo { Tile = true, Size = 60, HorizontalAlignment = HorizontalAlignment.Left };

        Button Option(string title, string detail, string style, Action choose)
        {
            var words = new StackPanel { Children = { new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Normal, Margin = new Thickness(0, 3, 0, 0) } } };
            var button = new Button { Content = words, Style = (Style)FindResource(style), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 10, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Left };
            button.Click += (_, _) =>
            {
                shell.Settings.Welcomed = true;
                choose();
                shell.SaveSettings();
                Close();
            };
            return button;
        }

        Content = new StackPanel
        {
            Margin = new Thickness(28),
            Children =
            {
                mark,
                new TextBlock { Text = "Welcome to Ledge", FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) },
                new TextBlock { Text = "You can change this at any time in the settings.", Style = (Style)FindResource("QuietText"), Margin = new Thickness(0, 0, 0, 8) },
                Option("Try it beside the taskbar", "Windows stays as it is. Good for a first look.", "Primary", () => { }),
                Option("Use it instead of the taskbar", "Hides the Windows taskbar, and Win, Win+V, Win+A and Alt+Tab open Ledge. All of it comes back when Ledge ends.", "Soft", () =>
                {
                    var s = shell.Settings;
                    s.ReplaceTaskbar = s.TakeWinKey = s.TakeWinV = s.TakeWinA = s.TakeAltTab = true;
                    shell.ApplyTaskbar();
                    shell.ApplyKeys();
                    shell.RebuildBars();
                }),
            },
        };
    }
}
