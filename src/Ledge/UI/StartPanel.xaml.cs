using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Ledge.Ai;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>One line of the results.</summary>
internal sealed class Result(string title, string kind, Action run)
{
    public string Title { get; } = title;
    public string Kind { get; } = kind;
    public string Detail { get; init; } = "";
    public string? Symbol { get; init; }
    /// <summary>An app or a file, whose own icon is shown.</summary>
    public string? Target { get; init; }
    public ImageSource? Icon => Target is null ? null : Icons.Get(Target);
    public bool IsApp { get; init; }
    public Action Run { get; } = run;
}

internal sealed record AppEntry(string Id, string Name)
{
    public ImageSource? Icon => Icons.Get(Id);
}

/// <summary>Apps, and a search that also answers: sums, units, weather, timers, to-dos.</summary>
internal sealed partial class StartPanel : PanelWindow
{
    [DllImport("user32")] private static extern bool LockWorkStation();
    [DllImport("powrprof")] private static extern bool SetSuspendState(bool hibernate, bool force, bool wakeupEventsDisabled);

    private readonly DispatcherTimer _pause = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private CancellationTokenSource _slow = new();

    public StartPanel(Shell shell, Screen screen) : base(shell, screen, PanelSide.Left, 640)
    {
        InitializeComponent();
        _pause.Tick += (_, _) => { _pause.Stop(); _ = LookFurtherAsync(Query.Text); };
        ShowApps();
        shell.CatalogChanged += ShowApps;
        Closed += (_, _) =>
        {
            shell.CatalogChanged -= ShowApps;
            _pause.Stop();
            _slow.Cancel();
        };
        Activated += (_, _) => Query.Focus();
        if (!shell.Ai.IsReady) return;
        Query.Tag = "Search or ask, for example: remind me to call Anna tomorrow at 3";
        // While the user is still typing, so the answer comes sooner.
        shell.Ai.Prepare();
    }

    private void ShowApps()
    {
        Pinned.Children.Clear();
        foreach (var pin in (Shell.Settings.Pins ?? []).Take(12))
        {
            var face = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            if (Icons.Get(pin.Id) is { } image)
            {
                var icon = new Image { Source = image, Width = 36, Height = 36 };
                Motion.SetLift(icon, 1.16);
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                face.Children.Add(icon);
            }
            else
            {
                var letter = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(11), Child = new TextBlock { Text = pin.Name[..1], FontSize = 16, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                letter.SetResourceReference(Border.BackgroundProperty, "Raised");
                face.Children.Add(letter);
            }
            face.Children.Add(new TextBlock { Text = pin.Name, FontSize = 12, Margin = new Thickness(0, 7, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 84 });
            var button = new Button { Content = face, Padding = new Thickness(4, 10, 4, 8), Margin = new Thickness(0, 0, 4, 4), ToolTip = pin.Name };
            button.Click += (_, _) => Shell.Launch(pin.Id);
            Pinned.Children.Add(button);
        }
        PinnedHeading.Visibility = Pinned.Visibility = Pinned.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        const int perRow = 6;
        All.ItemsSource = Shell.Catalog.Select(a => new AppEntry(a.Id, a.Name)).Chunk(perRow).ToList();
        if (Query.Text.Length > 0) Search();
    }

    // ---- searching

    private void OnQuery(object sender, TextChangedEventArgs e) => Search();

    private void Search()
    {
        _slow.Cancel();
        _pause.Stop();
        var query = Query.Text.Trim();
        Browse.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Found.Visibility = query.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ShowCard(null);
        if (query.Length == 0) return;

        var results = new List<Result>();
        var intent = Intents.Read(query, DateTime.Now);
        switch (intent)
        {
            case Intent.Answer answer:
                ShowAnswer(answer);
                results.Add(new Result($"Copy {answer.Text}", answer.Kind, () => { Copy(answer.Text); Close(); }) { Symbol = "calculator" });
                break;
            case Intent.StartTimer timer:
                results.Add(new Result($"Start a timer for {Durations.Format(timer.Length)}", "Timer", () => { Shell.StartTimer(timer.Length, timer.Label); Close(); }) { Symbol = "timer", Detail = timer.Label });
                break;
            case Intent.AddTodo todo:
                results.Add(new Result($"Add “{todo.Text}”", "To-do", () => { Shell.Agenda.Todos.Insert(0, new TodoItem { Text = todo.Text }); Shell.SaveAgenda(); Close(); }) { Symbol = "check" });
                break;
            case Intent.AddEvent { Entry: var entry }:
                results.Add(new Result($"Add “{entry.Title}”", "Event", () => { Shell.Agenda.AddEvent(entry); Shell.SaveAgenda(); Close(); }) { Symbol = "calendar", Detail = entry.Start!.Value.ToString(entry.AllDay ? "D" : "f") });
                break;
            case Intent.ShowWeather { Place: "" }:
                if (Shell.Live.Weather is { } here) ShowWeather(here);
                else results.Add(new Result("Choose a place for the weather", "Weather", () => Shell.Toggle(PanelKind.Settings)) { Symbol = "cloud" });
                break;
            case Intent.OpenUrl open:
                results.Add(new Result(open.Title, "Web", () => { Apps.Open(open.Url); Close(); }) { Symbol = "globe" });
                break;
        }

        const int mostApps = 6;
        results.AddRange(Shell.Catalog
            .Select(a => (App: a, Score: Fuzzy.Score(a.Name, query)))
            .Where(a => a.Score > 0)
            // What is started often moves up, but not past a clearly better name.
            .OrderByDescending(a => a.Score + Math.Min(90, Shell.Settings.Launches.GetValueOrDefault(a.App.Id) * 6))
            .Take(mostApps)
            .Select(a => new Result(a.App.Name, "App", () => Shell.Launch(a.App.Id)) { Target = a.App.Id, IsApp = true }));
        results.Add(WebResult(query));
        if (Shell.Ai.IsReady && intent is null && query.Length > 2)
        {
            // A sentence is meant for it. A word or two is more likely an app or a file.
            const int clearlyAnApp = 500;
            var sentence = query.Count(c => c == ' ') >= 2 && !Shell.Catalog.Any(a => Fuzzy.Score(a.Name, query) >= clearlyAnApp);
            results.Insert(sentence ? 0 : results.Count - 1, new Result($"Ask “{query}”", "AI", () => _ = AskAsync(query)) { Symbol = "spark" });
        }

        Results.ItemsSource = results;
        Results.SelectedIndex = 0;
        _pause.Start();
    }

    private Result WebResult(string query)
        => new($"Search the web for “{query}”", Shell.Settings.SearchEngine, () => { Apps.Open(Intents.WebSearch(Shell.Settings.SearchEngine, query)); Close(); }) { Symbol = "globe" };

    /// <summary>Files and the weather elsewhere take longer, so they wait for a pause in the typing.</summary>
    private async Task LookFurtherAsync(string text)
    {
        _slow = new CancellationTokenSource();
        var cancel = _slow.Token;
        var query = text.Trim();
        try
        {
            if (Intents.Read(query, DateTime.Now) is Intent.ShowWeather { Place.Length: > 1 } weather)
            {
                var place = (await Shell.Weather.FindPlacesAsync(weather.Place, cancel)).FirstOrDefault();
                if (place is null) return;
                var report = await Shell.Weather.GetAsync(place, cancel);
                if (!cancel.IsCancellationRequested) ShowWeather(report);
                return;
            }
            const int mostFiles = 8;
            var files = await Task.Run(() => Apps.FindFiles(query, mostFiles), cancel);
            if (cancel.IsCancellationRequested || files.Count == 0) return;
            var chosen = Results.SelectedIndex;
            var results = Results.ItemsSource.Cast<Result>().ToList();
            results.InsertRange(results.Count - 1, files.Select(f => new Result(Path.GetFileName(f), "File", () => { Apps.OpenFile(f); Close(); }) { Target = f, Detail = Path.GetDirectoryName(f) ?? "" }));
            Results.ItemsSource = results;
            Results.SelectedIndex = chosen;
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is HttpRequestException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Log.Write("search", e);
        }
    }

    /// <summary>Finds out what the user means and shows it as the first line, to be confirmed with Enter.</summary>
    private async Task AskAsync(string query)
    {
        _slow.Cancel();
        _pause.Stop();
        _slow = new CancellationTokenSource();
        var cancel = _slow.Token;
        ShowCard(Thinking());
        Results.ItemsSource = null;
        Result[] others = [WebResult(query)];
        try
        {
            var wish = await Shell.Ai.UnderstandAsync(query, cancel);
            if (cancel.IsCancellationRequested) return;
            switch (wish)
            {
                case Wish.Say say:
                    ShowCard(Words(say.Text, "Written by AI on this computer. It can be wrong."));
                    others = [new Result("Copy the answer", "Copy", () => { Copy(say.Text); Close(); }) { Symbol = "clipboard" }, .. others];
                    break;
                case Wish.Weather { Town: "" } when Shell.Live.Weather is { } here:
                    ShowWeather(here);
                    break;
                case Wish.Weather { Town.Length: > 0 } weather when (await Shell.Weather.FindPlacesAsync(weather.Town, cancel)).FirstOrDefault() is { } place:
                    var report = await Shell.Weather.GetAsync(place, cancel);
                    if (cancel.IsCancellationRequested) return;
                    ShowWeather(report);
                    break;
                case { } other when Wishes.Offer(other, query, Shell, Close) is { } offer:
                    ShowCard(Words(offer.Title, offer.Detail.Length > 0 ? $"{offer.Detail}. Press Enter if that is right." : "Press Enter if that is right."));
                    others = [offer, .. others];
                    break;
                default:
                    ShowCard(Words("I did not understand that.", "Try it in other words, for example “timer 10 min” or “open Word”."));
                    break;
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e)
        {
            Log.Write("ask", e);
            ShowCard(Words("That did not work.", e is AiException or HttpRequestException ? e.Message : "Please try again."));
        }
        Results.ItemsSource = others;
        Results.SelectedIndex = 0;
    }

    private StackPanel Words(string text, string detail) => new()
    {
        Children =
        {
            new TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 220 },
            new TextBlock { Text = detail, Style = (Style)FindResource("QuietText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) },
        },
    };

    private static Row Thinking() => new()
    {
        Gap = 12,
        Children = { new Beat { Playing = true, Width = 22, Height = 20, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = "Thinking…", FontSize = 16, VerticalAlignment = VerticalAlignment.Center } },
    };

    // ---- the card above the results

    private void ShowCard(UIElement? content)
    {
        Card.Child = content;
        Card.Visibility = content is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowAnswer(Intent.Answer answer)
        => ShowCard(new StackPanel
        {
            Children =
            {
                new TextBlock { Text = Query.Text.Trim(), Style = (Style)FindResource("QuietText") },
                new TextBlock { Text = answer.Text, FontSize = 30, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("BigFont"), TextTrimming = TextTrimming.CharacterEllipsis },
            },
        });

    private void ShowWeather(WeatherReport report)
    {
        var view = new WeatherView();
        ShowCard(view);
        view.Show(report, Shell.Live);
    }

    private static void Copy(string text)
    {
        try { Clipboard.SetText(text); }
        catch (COMException e) { Log.Write("clipboard", e); }
    }

    // ---- keys and clicks

    private void OnQueryKey(object sender, KeyEventArgs e)
    {
        if (Found.Visibility != Visibility.Visible)
        {
            if (e.Key != Key.Down || All.Items.Count == 0) return;
            (Pinned.Children.Count > 0 ? (UIElement)Pinned : All).MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            e.Handled = true;
            return;
        }
        switch (e.Key)
        {
            case Key.Down when Results.SelectedIndex < Results.Items.Count - 1: Results.SelectedIndex++; break;
            case Key.Up when Results.SelectedIndex > 0: Results.SelectedIndex--; break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Control: WebResult(Query.Text.Trim()).Run(); break;
            case Key.Enter: (Results.SelectedItem as Result)?.Run(); break;
            case Key.Escape: Query.Clear(); break;
            case Key.Down or Key.Up: break;
            default: return;
        }
        e.Handled = true;
        if (Results.SelectedItem is { } item) Results.ScrollIntoView(item);
    }

    // The window closes on Escape before the box sees it, unless there is something to clear first.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Query.Text.Length > 0)
        {
            Query.Clear();
            Query.Focus();
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    private static T? Clicked<T>(MouseButtonEventArgs e) where T : class => (e.OriginalSource as FrameworkElement)?.DataContext as T;

    private void OnResultClick(object sender, MouseButtonEventArgs e) => Clicked<Result>(e)?.Run();
    private void OnApp(object sender, RoutedEventArgs e) => Shell.Launch(((AppEntry)((FrameworkElement)sender).DataContext).Id);
    private void OnAppMenu(object sender, MouseButtonEventArgs e)
    {
        var app = (AppEntry)((FrameworkElement)sender).DataContext;
        ShowMenu(app.Id, app.Name, true);
    }
    private void OnResultMenu(object sender, MouseButtonEventArgs e)
    {
        if (Clicked<Result>(e) is { Target: { } target } result) ShowMenu(target, result.Title, result.IsApp);
    }

    private void ShowMenu(string target, string name, bool isApp)
    {
        var menu = new ContextMenu();
        void Add(string text, Action act)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
        if (isApp)
        {
            var pinned = Shell.Settings.Pins?.Exists(p => p.Id.Equals(target, StringComparison.OrdinalIgnoreCase)) == true;
            Add(pinned ? "Unpin from the bar" : "Pin to the bar", () => Shell.SetPinned(target, name, !pinned));
            Add("Run as administrator", () => Shell.Launch(target, true));
        }
        if (Path.IsPathFullyQualified(target)) Add("Show in folder", () => Apps.ShowInFolder(target));
        menu.IsOpen = menu.Items.Count > 0;
    }

    private void OnSettings(object sender, RoutedEventArgs e) => Shell.Toggle(PanelKind.Settings);

    private void OnLock(object sender, RoutedEventArgs e)
    {
        Close();
        LockWorkStation();
    }

    private void OnPower(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = PowerButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
        void Add(string text, Action act)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
        Add("Sleep", () => { Close(); SetSuspendState(false, false, false); });
        Add("Sign out", () => Shutdown("/l"));
        Add("Restart", () => Shutdown("/r /t 0"));
        Add("Shut down", () => Shutdown("/s /t 0"));
        menu.Items.Add(new Separator());
        Add("Quit Ledge", () => Application.Current.Shutdown());
        menu.IsOpen = true;
    }

    private static void Shutdown(string how) => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), how) { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
}
