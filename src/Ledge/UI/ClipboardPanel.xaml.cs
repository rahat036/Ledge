using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ledge.Ai;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

internal sealed class ClipRow(Clip clip, ClipboardWatcher watcher)
{
    public Clip Clip { get; } = clip;
    public string Symbol => Clip.Kind switch { ClipKind.Link => "link", ClipKind.Files => "file", ClipKind.Image => "image", ClipKind.Color => "", _ => "text" };
    public Brush Swatch => Clip.Kind == ClipKind.Color ? new SolidColorBrush(Theme.Parse(Clip.Text.Trim())) : (Brush)Application.Current.Resources["Raised"];
    public Brush PinColor => (Brush)Application.Current.Resources[Clip.Pinned ? "Accent" : "Quiet"];
    public ImageSource? Picture => Clip.Image is { } image ? watcher.Image(image, 260) : null;

    public string Preview
    {
        get
        {
            if (Clip.Kind == ClipKind.Files) return string.Join(", ", Clip.Text.Split('\n').Select(Path.GetFileName));
            const int enough = 300;
            var text = Clip.Text.Trim();
            return string.Join(' ', text[..Math.Min(text.Length, enough)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }
    }

    public string Detail
    {
        get
        {
            var age = DateTimeOffset.Now - Clip.CopiedAt;
            return age.TotalMinutes < 1 ? "just now"
                : age.TotalHours < 1 ? $"{age.TotalMinutes:0} min ago"
                : Clip.CopiedAt.LocalDateTime.Date == DateTime.Today ? Clip.CopiedAt.LocalDateTime.ToString("t", CultureInfo.CurrentCulture)
                : Clip.CopiedAt.LocalDateTime.ToString("d MMM, HH:mm", CultureInfo.CurrentCulture);
        }
    }
}

/// <summary>What was copied. Enter puts an entry right where the user was typing.</summary>
internal sealed partial class ClipboardPanel : PanelWindow
{
    private ClipKind? _kind;
    private CancellationTokenSource _writing = new();

    public ClipboardPanel(Shell shell, Screen screen) : base(shell, screen, PanelSide.Middle, 460)
    {
        InitializeComponent();
        foreach (var (name, kind) in new (string, ClipKind?)[] { ("All", null), ("Text", ClipKind.Text), ("Links", ClipKind.Link), ("Pictures", ClipKind.Image), ("Files", ClipKind.Files) })
        {
            var choice = new RadioButton { Content = name, Style = (Style)FindResource("Choice"), IsChecked = kind is null, Focusable = false };
            choice.Checked += (_, _) => { _kind = kind; ShowClips(); };
            Kinds.Children.Add(choice);
        }
        Activated += (_, _) => Query.Focus();
        shell.Clipboard.Changed += ShowClips;
        Closed += (_, _) => shell.Clipboard.Changed -= ShowClips;
        TranslateButton.Content = $"To {shell.Settings.TranslateTo}";
        Closed += (_, _) => _writing.Cancel();
        ShowClips();
    }

    // ---- the helper

    private void OnSelected(object sender, SelectionChangedEventArgs e)
        => Helper.Visibility = Shell.Ai.IsReadyForTexts && (Written.IsVisible || List.SelectedItem is ClipRow { Clip.Kind: ClipKind.Text }) ? Visibility.Visible : Visibility.Collapsed;

    private void OnSummarise(object sender, RoutedEventArgs e) => _ = WriteAsync(TextWork.Summarise);
    private void OnTranslate(object sender, RoutedEventArgs e) => _ = WriteAsync(TextWork.Translate(Shell.Settings.TranslateTo));
    private void OnCorrect(object sender, RoutedEventArgs e) => _ = WriteAsync(TextWork.Correct);

    private async Task WriteAsync(string instructions)
    {
        if (List.SelectedItem is not ClipRow { Clip: { Kind: ClipKind.Text } clip }) return;
        await _writing.CancelAsync();
        _writing = new CancellationTokenSource();
        var cancel = _writing.Token;
        var text = clip.Text.Trim();
        var cut = text.Length > TextWork.Longest;
        if (cut) text = text[..TextWork.Longest];

        Written.Visibility = Visibility.Visible;
        PasteWritten.IsEnabled = CopyWritten.IsEnabled = false;
        WrittenText.Text = "";
        var all = new System.Text.StringBuilder();
        WrittenNote.Text = "Writing…";
        try
        {
            await Shell.Ai.WorkOnAsync(instructions, text, part =>
            {
                if (cancel.IsCancellationRequested) return;
                WrittenText.Text = Asking.WithoutThoughts(all.Append(part).ToString());
                WrittenScroll.ScrollToEnd();
            }, cancel);
            if (cancel.IsCancellationRequested) return;
            var strange = Asking.NewNumbers(text, WrittenText.Text);
            WrittenNote.Text = strange.Count > 0
                ? $"Look closely: {string.Join(", ", strange)} is not in the original."
                : "Written by AI on this computer. Check names, dates and amounts." + (cut ? $" Only the first {TextWork.Longest} characters were used." : "");
            PasteWritten.IsEnabled = CopyWritten.IsEnabled = WrittenText.Text.Length > 0;
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write("write", e);
            WrittenNote.Text = e is AiException ? e.Message : "That did not work. Please try again.";
        }
    }

    private void OnPasteWritten(object sender, RoutedEventArgs e)
    {
        if (!CopyText()) return;
        Close();
        _ = Paste.IntoRememberedAsync();
    }

    private void OnCopyWritten(object sender, RoutedEventArgs e)
    {
        if (CopyText()) Close();
    }

    private bool CopyText()
    {
        try
        {
            Clipboard.SetText(WrittenText.Text.Trim());
            return true;
        }
        catch (System.Runtime.InteropServices.COMException e)
        {
            Log.Write("clipboard", e);
            WrittenNote.Text = "Another program is using the clipboard. Please try again.";
            return false;
        }
    }

    private void OnCloseWritten(object sender, RoutedEventArgs e)
    {
        _writing.Cancel();
        Written.Visibility = Visibility.Collapsed;
        OnSelected(sender, null!);
    }

    private void ShowClips()
    {
        var chosen = Math.Max(0, List.SelectedIndex);
        var rows = Shell.Clipboard.History.Find(Query.Text, _kind).Select(c => new ClipRow(c, Shell.Clipboard)).ToList();
        List.ItemsSource = rows;
        List.SelectedIndex = Math.Min(chosen, rows.Count - 1);
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = !Shell.Settings.KeepClipboard ? "The clipboard history is off.\nYou can turn it on in the settings."
            : Shell.Clipboard.History.Clips.Count == 0 ? "Copy something, and it appears here."
            : "Nothing matches.";
    }

    private void OnQuery(object sender, TextChangedEventArgs e)
    {
        List.SelectedIndex = 0;
        ShowClips();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var row = List.SelectedItem as ClipRow;
        var control = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.Down when List.SelectedIndex < List.Items.Count - 1: List.SelectedIndex++; break;
            case Key.Up when List.SelectedIndex > 0: List.SelectedIndex--; break;
            case Key.Enter when row is not null && control: Shell.Clipboard.Copy(row.Clip); Close(); break;
            case Key.Enter when row is not null: Use(row); break;
            case Key.P when row is not null && control: Shell.Clipboard.TogglePin(row.Clip); break;
            // In the middle of a word, Delete belongs to the text.
            case Key.Delete when row is not null && Query.CaretIndex == Query.Text.Length && Query.SelectionLength == 0: Shell.Clipboard.Remove(row.Clip); break;
            default: return;
        }
        e.Handled = true;
        if (List.SelectedItem is { } item) List.ScrollIntoView(item);
    }

    private void Use(ClipRow row)
    {
        if (!Shell.Clipboard.Copy(row.Clip)) return;
        Close();
        _ = Paste.IntoRememberedAsync();
    }

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        // A click on the pin is not a click on the entry.
        for (var at = e.OriginalSource as DependencyObject; at is Visual and not ListBoxItem; at = VisualTreeHelper.GetParent(at))
            if (at is Button) return;
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ClipRow row) Use(row);
    }

    private void OnPin(object sender, RoutedEventArgs e) => Shell.Clipboard.TogglePin(((ClipRow)((FrameworkElement)sender).DataContext).Clip);
    private void OnClear(object sender, RoutedEventArgs e) => Shell.Clipboard.Clear();
}

/// <summary>Remembers which window had the focus, to paste into it later.</summary>
internal static class Paste
{
    private static nint _window;

    public static void Remember(nint window) => _window = window;

    public static async Task IntoRememberedAsync()
    {
        if (_window == 0 || !Native.IsWindow(_window)) return;
        Desktop.BringForward(_window);
        // The window needs a moment to get the focus. If it does not, nothing is typed into whatever has it instead.
        for (var i = 0; i < 10; i++)
        {
            await Task.Delay(30);
            if (Native.GetForegroundWindow() != _window) continue;
            await Task.Delay(40);
            KeyboardHook.SendPaste();
            return;
        }
    }
}
