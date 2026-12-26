using System.Runtime.InteropServices;
using static Ledge.Platform.Native;

namespace Ledge.Platform;

/// <summary>A window the user would expect to find on a taskbar.</summary>
/// <param name="App">What its app is started with: an application user model id or a path.</param>
internal sealed record OpenWindow(nint Handle, string Title, string App, string Path);

internal sealed record Screen(nint Handle, string Device, Rect Bounds, Rect Work, bool Primary, double Scale);

internal static class Desktop
{
    private static readonly Dictionary<(nint, uint), (string App, string Path)> Known = [];

    public static List<Screen> Screens()
    {
        var screens = new List<Screen>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            screens.Add(Of(monitor));
            return true;
        }, 0);
        return screens;
    }

    private static Screen Of(nint monitor)
    {
        var info = InfoOf(monitor);
        var scale = GetDpiForMonitor(monitor, 0, out var x, out _) == 0 ? x / 96.0 : 1;
        return new Screen(monitor, info.Device, info.Bounds, info.Work, (info.Flags & 1) != 0, scale);
    }

    public static Screen ScreenUnderPointer()
    {
        GetCursorPos(out var point);
        return Of(MonitorFromPoint(point, 1));
    }

    /// <summary>In the order they lie on top of each other, the one in front first.</summary>
    public static List<OpenWindow> Windows()
    {
        var windows = new List<OpenWindow>();
        var seen = new HashSet<(nint, uint)>();
        EnumWindows((window, _) =>
        {
            if (!Belongs(window)) return true;
            GetWindowThreadProcessId(window, out var process);
            if (process == Environment.ProcessId) return true;
            // Asking for the app of a window is slow, and it does not change.
            seen.Add((window, process));
            if (!Known.TryGetValue((window, process), out var app))
            {
                var path = PathOfProcess(process) ?? "";
                app = (AppIdOf(window) ?? path, path);
                Known[(window, process)] = app;
            }
            windows.Add(new OpenWindow(window, TextOf(window), app.App, app.Path));
            return true;
        }, 0);
        foreach (var gone in Known.Keys.Where(k => !seen.Contains(k)).ToList()) Known.Remove(gone);
        return windows;
    }

    private static bool Belongs(nint window)
    {
        if (!IsWindowVisible(window)) return false;
        var style = (long)GetWindowLong(window, GWL_EXSTYLE);
        var forced = (style & WS_EX_APPWINDOW) != 0;
        if (!forced && ((style & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0 || GetWindow(window, GW_OWNER) != 0)) return false;
        // Suspended store apps and windows on other virtual desktops are "visible" but cloaked.
        if (DwmGetWindowAttribute(window, DWMWA_CLOAKED, out var cloaked, 4) == 0 && cloaked != 0) return false;
        return TextOf(window).Length > 0;
    }

    private static string? AppIdOf(nint window)
    {
        var id = new Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");
        var key = new PropertyKey(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
        const ushort wideString = 31;
        if (SHGetPropertyStoreForWindow(window, id, out var store) != 0 || store is null) return null;
        try
        {
            if (store.GetValue(key, out var value) != 0) return null;
            var text = value.Type == wideString ? Marshal.PtrToStringUni(value.Value) : null;
            PropVariantClear(ref value);
            return string.IsNullOrEmpty(text) ? null : text;
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    public static bool IsOurs(nint window)
    {
        GetWindowThreadProcessId(window, out var process);
        return process == Environment.ProcessId;
    }

    public static void Activate(nint window)
    {
        if (IsIconic(window)) ShowWindowAsync(window, SW_RESTORE);
        BringForward(window);
    }

    /// <summary>
    /// Windows lets a program change the window in front only if it had the latest input. Ledge's bar never
    /// takes the focus and the switcher gets its keys through a hook, so it presses a key that means nothing first.
    /// If that is not enough, it shares the input of the window in front for a moment, which gives it the same rights.
    /// </summary>
    public static void BringForward(nint window)
    {
        KeyboardHook.SendNothing();
        SetForegroundWindow(window);
        var front = GetForegroundWindow();
        if (front == window) return;

        var ours = GetCurrentThreadId();
        var theirs = front == 0 ? 0 : GetWindowThreadProcessId(front, out _);
        // Sharing input with a program that hangs would hang Ledge too.
        if (theirs != 0 && theirs != ours && !IsHungAppWindow(front) && AttachThreadInput(ours, theirs, true))
        {
            try { SetForegroundWindow(window); }
            finally { AttachThreadInput(ours, theirs, false); }
        }
        if (GetForegroundWindow() != window) SwitchToThisWindow(window, true);
    }

    public static void Minimize(nint window) => ShowWindowAsync(window, SW_MINIMIZE);

    public static void Close(nint window) => PostMessage(window, WM_CLOSE, 0, 0);

    /// <summary>The screen that a game or a film fills completely, if there is one.</summary>
    public static nint FullScreen()
    {
        var window = GetForegroundWindow();
        if (window == 0 || !IsWindowVisible(window)) return 0;
        GetWindowThreadProcessId(window, out var process);
        if (process == Environment.ProcessId || ClassOf(window) is "Progman" or "WorkerW" or "#32769" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow") return 0;
        var monitor = MonitorFromWindow(window, 2);
        var bounds = InfoOf(monitor).Bounds;
        return GetWindowRect(window, out var r) && r.Left <= bounds.Left && r.Top <= bounds.Top && r.Right >= bounds.Right && r.Bottom >= bounds.Bottom ? monitor : 0;
    }
}

/// <summary>Says when windows open, close, change their title or come to the front.</summary>
internal sealed class WindowWatcher : IDisposable
{
    private readonly WinEventProc _callback;
    private readonly nint[] _hooks;

    public WindowWatcher(Action changed)
    {
        _callback = (_, _, window, obj, child, _, _) =>
        {
            if (window != 0 && obj == 0 && child == 0) changed();
        };
        const uint outOfContext = 0, skipOwnProcess = 2;
        (uint First, uint Last)[] events = [(0x0003, 0x0003), (0x0016, 0x0017), (0x8001, 0x8003), (0x800C, 0x800C), (0x8017, 0x8018)];
        _hooks = [.. events.Select(e => SetWinEventHook(e.First, e.Last, 0, _callback, 0, 0, outOfContext | skipOwnProcess))];
    }

    public void Dispose()
    {
        foreach (var hook in _hooks) UnhookWinEvent(hook);
    }
}
