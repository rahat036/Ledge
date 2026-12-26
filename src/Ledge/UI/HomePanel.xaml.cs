using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>What plays, the timer, the weather, the calendar and the to-dos.</summary>
internal sealed partial class HomePanel : PanelWindow
{
    private DateTime _month = DateTime.Today, _day = DateTime.Today;

    public HomePanel(Shell shell, Screen screen) : base(shell, screen, PanelSide.Middle, 760)
    {
        InitializeComponent();
        shell.Live.PropertyChanged += OnLive;
        Closed += (_, _) => shell.Live.PropertyChanged -= OnLive;
        ShowWeather();
        ShowMonth();
        ShowEntries();
    }

    private void OnLive(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Live.Weather)) ShowWeather();
    }

    private void ShowWeather()
    {
        if (Shell.Live.Weather is { } report) Weather.Show(report, Shell.Live);
    }

    // ---- media and timer

    private void OnPrevious(object sender, RoutedEventArgs e) => _ = Shell.Media.PreviousAsync();
    private void OnPlay(object sender, RoutedEventArgs e) => _ = Shell.PlayPauseAsync();
    private void OnNext(object sender, RoutedEventArgs e) => _ = Shell.Media.NextAsync();
    private void OnSeek(object sender, MouseButtonEventArgs e)
    {
        if (Shell.Live.Media is { } media) _ = Shell.Media.SeekAsync(media.Length * Seek.Value);
        // Moving the slider replaced its binding.
        Seek.SetBinding(System.Windows.Controls.Primitives.RangeBase.ValueProperty, new System.Windows.Data.Binding(nameof(Live.MediaProgress)) { Mode = System.Windows.Data.BindingMode.OneWay });
    }

    private void OnTimer(object sender, RoutedEventArgs e)
        => Shell.StartTimer(TimeSpan.FromMinutes(int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture)), "");

    private void OnTimerMore(object sender, RoutedEventArgs e)
    {
        Shell.Agenda.Timer?.Extend(TimeSpan.FromMinutes(1), DateTimeOffset.Now);
        Shell.SaveAgenda();
    }

    private void OnTimerPause(object sender, RoutedEventArgs e)
    {
        Shell.Agenda.Timer?.TogglePause(DateTimeOffset.Now);
        Shell.SaveAgenda();
    }

    private void OnTimerStop(object sender, RoutedEventArgs e)
    {
        Shell.Agenda.Timer = null;
        Shell.SaveAgenda();
    }

    private void OnChoosePlace(object sender, RoutedEventArgs e) => Shell.Toggle(PanelKind.Settings);

    // ---- calendar

    private void OnPreviousMonth(object sender, RoutedEventArgs e) { _month = _month.AddMonths(-1); ShowMonth(); }
    private void OnNextMonth(object sender, RoutedEventArgs e) { _month = _month.AddMonths(1); ShowMonth(); }

    private void ShowMonth()
    {
        var culture = CultureInfo.CurrentCulture;
        MonthName.Text = _month.ToString("MMMM yyyy", culture);
        Days.Children.Clear();
        var days = MonthGrid.Days(_month, culture.DateTimeFormat.FirstDayOfWeek);
        foreach (var day in days.Take(7))
            Days.Children.Add(new TextBlock { Text = culture.DateTimeFormat.GetShortestDayName(day.DayOfWeek), Style = (Style)FindResource("QuietText"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });

        foreach (var day in days)
        {
            var today = day == DateTime.Today;
            var chosen = day == _day;
            var number = new TextBlock { Text = day.Day.ToString(culture), HorizontalAlignment = HorizontalAlignment.Center, FontWeight = today || chosen ? FontWeights.SemiBold : FontWeights.Normal };
            var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 1, 0, 0), Visibility = Shell.Agenda.On(day).Any() ? Visibility.Visible : Visibility.Hidden };
            dot.SetResourceReference(Border.BackgroundProperty, today ? "OnAccent" : "Accent");
            var button = new Button { Content = new StackPanel { Children = { number, dot } }, Height = 34, Padding = new Thickness(0, 4, 0, 0), Margin = new Thickness(1), Opacity = day.Month == _month.Month ? 1 : 0.4 };
            button.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, day.ToString("D", culture));
            if (today)
            {
                button.Style = (Style)FindResource("Primary");
                button.Padding = new Thickness(0, 4, 0, 0);
            }
            else if (chosen) button.SetResourceReference(BackgroundProperty, "AccentSoft");
            button.Click += (_, _) =>
            {
                _day = day;
                if (day.Month != _month.Month) _month = day;
                ShowMonth();
                ShowEntries();
            };
            Days.Children.Add(button);
        }
    }

    // ---- events and to-dos

    private void OnAdd(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || AddBox.Text.Trim().Length == 0) return;
        if (Shell.Agenda.Add(AddBox.Text, DateTime.Now) is { } added) _day = _month = added.Start.Date;
        AddBox.Clear();
        Shell.SaveAgenda();
        ShowMonth();
        ShowEntries();
    }

    private void ShowEntries()
    {
        Entries.Children.Clear();
        AddHeading(_day == DateTime.Today ? "Today" : _day.ToString("dddd, d MMMM", CultureInfo.CurrentCulture));
        var events = Shell.Agenda.On(_day).ToList();
        if (events.Count == 0) Entries.Children.Add(new TextBlock { Text = "No events", Style = (Style)FindResource("QuietText"), Margin = new Thickness(6, 4, 0, 6) });
        foreach (var item in events)
        {
            var time = new TextBlock { Text = item.AllDay ? "all day" : item.Start.ToString("t", CultureInfo.CurrentCulture), Style = (Style)FindResource("QuietText"), Width = 62, VerticalAlignment = VerticalAlignment.Center };
            AddEntry(time, new TextBlock { Text = item.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }, () => Shell.Agenda.Events.Remove(item));
        }

        AddHeading("To-dos");
        if (Shell.Agenda.Todos.Count == 0) Entries.Children.Add(new TextBlock { Text = "Nothing to do", Style = (Style)FindResource("QuietText"), Margin = new Thickness(6, 4, 0, 6) });
        foreach (var todo in Shell.Agenda.Todos.OrderBy(t => t.Done))
        {
            var text = new TextBlock { Text = todo.Text, TextTrimming = TextTrimming.CharacterEllipsis, TextDecorations = todo.Done ? TextDecorations.Strikethrough : null };
            var box = new CheckBox { Style = (Style)FindResource("Tick"), IsChecked = todo.Done, Content = text };
            box.Click += (_, _) =>
            {
                todo.Done = box.IsChecked == true;
                Shell.SaveAgenda();
                ShowEntries();
            };
            AddEntry(null, box, () => Shell.Agenda.Todos.Remove(todo));
        }
    }

    private void AddHeading(string text)
        => Entries.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Heading"), Margin = new Thickness(6, Entries.Children.Count == 0 ? 0 : 12, 0, 4) });

    private void AddEntry(UIElement? front, UIElement main, Action remove)
    {
        var delete = new Button { Content = new Icon { Kind = "close", Size = 13 }, Padding = new Thickness(6), ToolTip = "Delete" };
        delete.SetResourceReference(ForegroundProperty, "Quiet");
        delete.Click += (_, _) =>
        {
            remove();
            Shell.SaveAgenda();
            ShowMonth();
            ShowEntries();
        };
        DockPanel.SetDock(delete, Dock.Right);
        var row = new DockPanel { Margin = new Thickness(6, 1, 6, 1), Children = { delete } };
        if (front is not null) row.Children.Add(front);
        row.Children.Add(main);
        Entries.Children.Add(row);
    }
}
