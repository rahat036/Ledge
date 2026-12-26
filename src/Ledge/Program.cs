using System.Globalization;
using System.IO.Pipes;
using System.Windows;
using Ledge.Platform;

namespace Ledge;

internal static class Program
{
    private const string Usage = """
        Ledge, a desktop shell for Windows 11

          Ledge                      start, or open Start if it is running
          Ledge --open <panel>       start, home, media, clipboard, quick, settings or about
          Ledge --restore            bring the Windows taskbar back
          Ledge --quit               end the copy that is running
          Ledge --demo               made-up data, nothing is read or saved
        """;

    // Signed-in users of the same computer each have a session, and each may run a copy.
    private static readonly string Channel = $"Ledge-{Environment.UserName}-{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    [STAThread]
    public static int Main(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case "--guard" when args.Length == 2 && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var process):
                Taskbar.Guard(process);
                return 0;
            case "--restore":
                Quit();
                Taskbar.Restore();
                return 0;
            case "--quit":
                Quit();
                return 0;
            // Used by the installer, which may run as somebody else.
            case "--autostart":
                Shell.SetAutostart(true);
                return 0;
            // Started by Ledge itself: the part that holds the model, on its own so that its memory can be given back.
            case "--ai" when args.Length == 2:
                return Ai.AiHost.Run(args[1]);
            case "--help" or "-h" or "/?":
                MessageBox.Show(Usage, "Ledge");
                return 0;
        }

        var open = Array.IndexOf(args, "--open");
        var panel = open >= 0 && open + 1 < args.Length ? args[open + 1] : null;
        using var single = new Mutex(true, Channel, out var first);
        if (!first && args.Contains("--wait")) first = Free(single);
        if (!first)
        {
            Send(panel ?? "start");
            return 0;
        }

        var app = new App(demo: args.Contains("--demo"), panel);
        _ = ListenAsync(app);
        return app.Run();
    }

    /// <summary>Waits for the running copy to end, but not for ever.</summary>
    private static bool Free(Mutex single)
    {
        try { return single.WaitOne(TimeSpan.FromSeconds(10)); }
        catch (AbandonedMutexException) { return true; }
    }

    /// <summary>Returns when the other copy has really ended, so an installer can replace its files.</summary>
    private static void Quit()
    {
        Send("quit");
        using var single = new Mutex(false, Channel);
        if (Free(single)) single.ReleaseMutex();
    }

    // The other side only lets this user in. The client does not check the same, because an uninstaller that runs as
    // administrator would then refuse to talk to a Ledge that does not.
    private static void Send(string command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Channel, PipeDirection.Out);
            pipe.Connect(1500);
            using var writer = new StreamWriter(pipe);
            writer.WriteLine(command);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // Nobody is there to hear it.
        }
    }

    private static async Task ListenAsync(App app)
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(Channel, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync().ConfigureAwait(false);
                using var reader = new StreamReader(pipe);
                if (await reader.ReadLineAsync().ConfigureAwait(false) is { } command) _ = app.Dispatcher.BeginInvoke(() => app.Command(command));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                Log.Write("commands", e);
                await Task.Delay(1000).ConfigureAwait(false);
            }
        }
    }
}
