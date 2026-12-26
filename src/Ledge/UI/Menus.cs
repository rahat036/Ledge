using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>
/// A menu of the bar. The bar never takes the focus, and a menu without it would stay open when the user clicks
/// somewhere else. So a window of Ledge takes the focus before the menu opens, and gives it back afterwards.
/// </summary>
internal sealed class BarMenu : ContextMenu
{
    public BarMenu()
    {
        SetResourceReference(StyleProperty, typeof(ContextMenu));
        Closed += (_, _) => (Application.Current as App)?.GiveBackFocus();
    }

    /// <summary>Has to be called before the menu opens: a menu closes as soon as another window comes forward.</summary>
    public static void Prepare(Window owner) => Desktop.BringForward(new WindowInteropHelper(owner).Handle);

    public void Add(string text, Action act)
    {
        // A text block, because an underscore in a title would otherwise become an access key.
        var item = new MenuItem { Header = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis } };
        item.Click += (_, _) => act();
        Items.Add(item);
    }

    /// <summary>The menu of Ledge itself: on the bar and on its icon in the notification area.</summary>
    public void FillMain(Shell shell)
    {
        Items.Clear();
        Add("Settings", () => shell.Toggle(PanelKind.Settings));
        Add("Task Manager", () => Apps.OpenFile("taskmgr.exe"));
        Add("About Ledge", () => shell.Toggle(PanelKind.About));
        Items.Add(new Separator());
        Add("Restart Ledge", shell.Restart);
        Add("Quit Ledge", () => Application.Current.Shutdown());
    }
}

/// <summary>Corners of the light on a button. A button at the end of an island has to follow its shape.</summary>
internal static class Corner
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached("Radius", typeof(CornerRadius), typeof(Corner), new PropertyMetadata(new CornerRadius(12)));
    public static CornerRadius GetRadius(DependencyObject target) => (CornerRadius)target.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject target, CornerRadius value) => target.SetValue(RadiusProperty, value);
}
