using System.Diagnostics;
using System.Globalization;
using static Ledge.Platform.Native;

namespace Ledge.Platform;

/// <summary>
/// Hides the Windows taskbar and brings it back. What it was like is written to a file before anything is
/// hidden. While that file exists there is something to restore: on exit, by the guard process, or at the next start.
/// </summary>
internal static class Taskbar
{
    private static string Note => Path.Combine(AppFolders.Data, "taskbar.txt");

    private static bool _guarded;

    public static bool IsHidden => File.Exists(Note);

    /// <summary>The taskbars of Explorer, one per screen.</summary>
    public static List<nint> Windows()
    {
        var found = new List<nint>();
        foreach (var name in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            nint window = 0;
            while ((window = FindWindowEx(0, window, name, null)) != 0) found.Add(window);
        }
        return found;
    }

    public static void Hide()
    {
        if (!IsHidden)
        {
            var data = Data();
            var state = (int)SHAppBarMessage(ABM_GETSTATE, ref data);
            SafeWrite(state.ToString(CultureInfo.InvariantCulture));
        }
        // A taskbar that is merely hidden still keeps its strip of the screen. One that hides itself does not.
        SetState(ABS_AUTOHIDE);
        HideWindows();
    }

    /// <summary>Explorer shows the taskbar again now and then, for example after it was restarted.</summary>
    public static void HideWindows()
    {
        foreach (var window in Windows())
            if (IsWindowVisible(window)) ShowWindow(window, SW_HIDE);
    }

    /// <summary>
    /// Shows the taskbar for a while. It must not hide itself meanwhile: then it would wait below the edge of
    /// the screen, and there would be nothing to see. The note stays, so it is still put back in the end.
    /// </summary>
    public static void Peek()
    {
        ShowWindows();
        SetState(ABS_ALWAYSONTOP);
    }

    /// <summary>How much of a screen its taskbar covers at the bottom.</summary>
    public static int HeightOn(Screen screen)
    {
        foreach (var window in Windows())
            if (MonitorFromWindow(window, 2) == screen.Handle && GetWindowRect(window, out var place) && place.Width > place.Height) return Math.Min(place.Height, screen.Bounds.Height / 4);
        return 0;
    }

    /// <summary>Whether the pointer is on the taskbar, on its hidden icons or on a menu.</summary>
    public static bool IsUnderPointer()
    {
        const uint root = 2;
        GetCursorPos(out var pointer);
        var name = ClassOf(GetAncestor(WindowFromPoint(pointer), root));
        return name is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "TopLevelWindowForOverflowXamlIsland" or "NotifyIconOverflowWindow" or "Xaml_WindowedPopupClass" or "#32768";
    }

    public static void ShowWindows()
    {
        foreach (var window in Windows()) ShowWindow(window, SW_SHOWNA);
    }

    public static void Restore()
    {
        ShowWindows();
        if (!IsHidden) return;
        // If the file cannot be read, a taskbar that stays is the safe choice.
        var state = 0;
        try { int.TryParse(File.ReadAllText(Note), NumberStyles.Integer, CultureInfo.InvariantCulture, out state); } catch (IOException) { }
        SetState(state);
        try { File.Delete(Note); } catch (IOException) { }
    }

    private static void SafeWrite(string text) => Core.SafeFile.Write(Note, System.Text.Encoding.ASCII.GetBytes(text));

    private static AppBarData Data() => new() { Size = System.Runtime.InteropServices.Marshal.SizeOf<AppBarData>(), Window = FindWindowEx(0, 0, "Shell_TrayWnd", null) };

    private static void SetState(int state)
    {
        var data = Data();
        if (data.Window == 0) return;
        data.Param = state;
        SHAppBarMessage(ABM_SETSTATE, ref data);
    }

    /// <summary>Starts a second copy of this program that only waits for this one to end. One is enough.</summary>
    public static void StartGuard()
    {
        if (_guarded) return;
        _guarded = true;
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add("--guard");
        start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Process.Start(start)?.Dispose();
    }

    public static void Guard(int process)
    {
        try
        {
            using var watched = Process.GetProcessById(process);
            watched.WaitForExit();
        }
        catch (ArgumentException)
        {
            // It has ended already.
        }
        if (IsHidden) Restore();
    }
}

internal static class AppFolders
{
    /// <summary>LEDGE_HOME moves everything Ledge stores, which is handy for trying things out.</summary>
    public static string Data { get; } = Environment.GetEnvironmentVariable("LEDGE_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ledge");

    public static string Pictures => Path.Combine(Data, "clipboard");
}
