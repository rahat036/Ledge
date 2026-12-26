using System.Windows;
using System.Windows.Threading;
using Ledge.Platform;
using Ledge.UI;

namespace Ledge;

internal sealed class App : Application
{
    private readonly bool _demo;
    private readonly string? _panel;
    private Shell? _shell;

    public App(bool demo, string? panel)
    {
        (_demo, _panel) = (demo, panel);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Ledge;component/UI/Theme.xaml", UriKind.Relative) });

        // One panel that fails should not take the bar with it. The guard covers everything worse.
        DispatcherUnhandledException += (_, e) =>
        {
            Log.Write("interface", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception error) Log.Write("fatal", error);
            if (Taskbar.IsHidden) Taskbar.Restore();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _shell = new Shell(_demo);
        _shell.Start();
        if (_panel is not null) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Command(_panel));
    }

    public void GiveBackFocus() => _shell?.GiveBackFocus();

    public void Command(string command)
    {
        if (command == "quit") Shutdown();
        else if (Enum.TryParse<PanelKind>(command, true, out var panel)) _shell?.Toggle(panel);
        else if (command == "switcher") _shell?.PreviewSwitcher();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _shell?.Dispose();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        base.OnExit(e);
    }
}
