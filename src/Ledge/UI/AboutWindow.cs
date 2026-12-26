using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ledge.UI;

/// <summary>Who made Ledge, and which version this is.</summary>
internal sealed class AboutWindow : CenteredWindow
{
    public AboutWindow() : base("About Ledge", 420)
    {
        var mark = new Logo { Tile = true, Size = 84, HorizontalAlignment = HorizontalAlignment.Center };
        var close = new Button { Content = "Close", Style = (Style)FindResource("Primary"), Padding = new Thickness(28, 9, 28, 9), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0), IsDefault = true };
        close.Click += (_, _) => Close();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        TextBlock Middle(string text, string style, Thickness margin, double size) => new() { Text = text, Style = (Style)FindResource(style), FontSize = size, Margin = margin, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var page = new StackPanel
        {
            Margin = new Thickness(28, 30, 28, 26),
            Children =
            {
                mark,
                Middle("Ledge", "Heading", new Thickness(0, 12, 0, 0), 26),
                Middle($"Version {typeof(App).Assembly.GetName().Version?.ToString(3)} · A desktop shell for Windows 11", "QuietText", new Thickness(0, 4, 0, 20), 12),
                Developer(this),
                Middle("MIT licence · Weather by Open-Meteo (CC BY 4.0)\nAn independent project, not affiliated with or endorsed by Microsoft.", "QuietText", new Thickness(0, 18, 0, 0), 11),
                close,
            },
        };
        Motion.SetCascade(page, true);
        Content = page;
    }

    /// <summary>The card about the developer, also shown in the settings.</summary>
    public static Border Developer(FrameworkElement owner)
    {
        var initials = new TextBlock { Text = "RR", FontSize = 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        initials.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
        var face = new Border { Width = 52, Height = 52, CornerRadius = new CornerRadius(26), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top, Child = initials };
        face.SetResourceReference(Border.BackgroundProperty, "AccentGloss");

        var quiet = (Style)owner.FindResource("QuietText");
        var words = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "Developer", Style = quiet, FontSize = 11 },
                new TextBlock { Text = "Rezwanur Rahman", FontSize = 17, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)owner.FindResource("BigFont"), Margin = new Thickness(0, 1, 0, 4) },
                new TextBlock { Text = "Microsoft Most Valuable Professional (Microsoft MVP) – Microsoft Foundry", TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = "Innsbruck, Austria", Style = quiet, Margin = new Thickness(0, 4, 0, 0) },
            },
        };
        var card = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(16, 14, 16, 14), Child = new DockPanel { Children = { face, words } } };
        card.SetResourceReference(Border.BackgroundProperty, "Back");
        card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        return card;
    }
}
