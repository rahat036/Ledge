using System.Runtime.InteropServices;
using System.Text;

namespace Ledge.Platform;

/// <summary>The Windows functions Ledge calls, in one place.</summary>
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
        public readonly bool Contains(Point p, int margin = 0) => p.X >= Left - margin && p.X < Right + margin && p.Y >= Top - margin && p.Y < Bottom + margin;
    }

    [StructLayout(LayoutKind.Sequential)]
    public record struct Point(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    public struct Size { public int Width, Height; }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool SetDllDirectory(string folder);

    // ---- windows

    public delegate bool EnumWindowsProc(nint window, nint data);
    public delegate void WinEventProc(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time);

    [DllImport("user32")] public static extern bool EnumWindows(EnumWindowsProc callback, nint data);
    [DllImport("user32")] public static extern bool EnumChildWindows(nint window, EnumWindowsProc callback, nint data);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint SendMessageTimeout(nint window, uint message, nint w, nint l, uint flags, uint milliseconds, out nint result);
    [DllImport("user32")] public static extern bool IsWindow(nint window);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] public static extern bool IsIconic(nint window);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetWindowText(nint window, StringBuilder text, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(nint window, StringBuilder text, int size);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLong(nint window, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetWindowLong(nint window, int index, nint value);
    [DllImport("user32")] public static extern nint GetWindow(nint window, uint relation);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern nint SetFocus(nint window);
    [DllImport("user32")] public static extern nint GetFocus();
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] public static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("user32")] public static extern bool IsHungAppWindow(nint window);
    [DllImport("user32")] public static extern void SwitchToThisWindow(nint window, bool likeAltTab);
    [DllImport("user32")] public static extern bool ShowWindow(nint window, int how);
    [DllImport("user32")] public static extern bool ShowWindowAsync(nint window, int how);
    [DllImport("user32")] public static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32")] public static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PostMessage(nint window, uint message, nint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowEx(nint parent, nint after, string? className, string? title);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32")] public static extern nint WindowFromPoint(Point point);
    [DllImport("user32")] public static extern nint GetAncestor(nint window, uint kind);
    [DllImport("user32")] public static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] public static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(nint hook);

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowPosition { public nint Window, After; public int X, Y, Width, Height; public uint Flags; }
    public const int WM_WINDOWPOSCHANGING = 0x46;

    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
    public const int SW_HIDE = 0, SW_MINIMIZE = 6, SW_SHOWNA = 8, SW_RESTORE = 9;
    public const uint GW_OWNER = 4;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
    public const uint WM_CLOSE = 0x10;
    public static readonly nint HWND_TOPMOST = -1;

    public static string TextOf(nint window)
    {
        var text = new StringBuilder(512);
        GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    public static string ClassOf(nint window)
    {
        var text = new StringBuilder(256);
        GetClassName(window, text, text.Capacity);
        return text.ToString();
    }

    // ---- monitors

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MonitorInfo
    {
        public int Size;
        public Rect Bounds, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    public delegate bool EnumMonitorsProc(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32")] public static extern bool EnumDisplayMonitors(nint dc, nint clip, EnumMonitorsProc callback, nint data);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32")] public static extern nint MonitorFromWindow(nint window, uint fallback);
    [DllImport("user32")] public static extern nint MonitorFromPoint(Point point, uint fallback);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);

    public static MonitorInfo InfoOf(nint monitor)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = "" };
        GetMonitorInfo(monitor, ref info);
        return info;
    }

    // ---- taskbar and reserved screen space

    [StructLayout(LayoutKind.Sequential)]
    public struct AppBarData
    {
        public int Size;
        public nint Window;
        public uint Callback, Edge;
        public Rect Rect;
        public nint Param;
    }

    [DllImport("shell32")] public static extern nint SHAppBarMessage(uint message, ref AppBarData data);
    public const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABM_GETSTATE = 4, ABM_SETSTATE = 10;
    public const int ABS_AUTOHIDE = 1, ABS_ALWAYSONTOP = 2;

    // ---- keyboard

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyboardHookData { public uint Key, Scan, Flags, Time; public nint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyInput { public ushort Key, Scan; public uint Flags, Time; public nint Extra; }

    // The real structure is a union whose largest member is the mouse input, hence the size.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public KeyInput Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public Point Point; }

    public delegate nint HookProc(int code, nint w, nint l);
    [DllImport("user32", SetLastError = true)] public static extern nint SetWindowsHookEx(int kind, HookProc callback, nint module, uint thread);
    [DllImport("user32")] public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] public static extern nint CallNextHookEx(nint hook, int code, nint w, nint l);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] public static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32")] public static extern int GetMessage(out Message message, nint window, uint min, uint max);
    [DllImport("user32")] public static extern bool PostThreadMessage(uint thread, uint message, nint w, nint l);
    [DllImport("kernel32")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandle(string? name);

    // ---- desktop window manager

    [StructLayout(LayoutKind.Sequential)]
    public struct ThumbnailProperties
    {
        public uint Flags;
        public Rect Destination, Source;
        public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool Visible;
        [MarshalAs(UnmanagedType.Bool)] public bool ClientAreaOnly;
    }

    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("dwmapi")] public static extern int DwmRegisterThumbnail(nint destination, nint source, out nint thumbnail);
    [DllImport("dwmapi")] public static extern int DwmUnregisterThumbnail(nint thumbnail);
    [DllImport("dwmapi")] public static extern int DwmQueryThumbnailSourceSize(nint thumbnail, out Size size);
    [DllImport("dwmapi")] public static extern int DwmUpdateThumbnailProperties(nint thumbnail, ref ThumbnailProperties properties);
    public const int DWMWA_CLOAKED = 14, DWMWA_CORNERS = 33, DWMWA_BORDER = 34;

    // ---- processes

    [DllImport("kernel32", SetLastError = true)] public static extern nint OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32")] public static extern bool CloseHandle(nint handle);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder name, ref int size);

    public static string? PathOfProcess(uint id)
    {
        const uint limitedInformation = 0x1000;
        var process = OpenProcess(limitedInformation, false, id);
        if (process == 0) return null;
        try
        {
            var name = new StringBuilder(1024);
            var size = name.Capacity;
            return QueryFullProcessImageName(process, 0, name, ref size) ? name.ToString() : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    // ---- system load

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatus
    {
        public uint Size, Load;
        public ulong TotalPhysical, FreePhysical, TotalPage, FreePage, TotalVirtual, FreeVirtual, FreeExtended;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PowerStatus { public byte OnLine, Flags, Percent, Saver; public int LifeTime, FullLifeTime; }

    [DllImport("kernel32")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] public static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32")] public static extern bool GetSystemPowerStatus(out PowerStatus status);

    // ---- clipboard

    [DllImport("user32")] public static extern bool AddClipboardFormatListener(nint window);
    [DllImport("user32")] public static extern bool RemoveClipboardFormatListener(nint window);
    public const int WM_CLIPBOARDUPDATE = 0x031D;

    // ---- icons

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct FileInfoData
    {
        public nint Icon;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageSize, XPels, YPels, Used, Important;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapData { public int Type, Width, Height, Stride; public short Planes, Bits; public nint Pixels; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory { [PreserveSig] int GetImage(Size size, int flags, out nint bitmap); }

    [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHCreateItemFromParsingName(string path, nint context, in Guid id, [MarshalAs(UnmanagedType.Interface)] out object? item);
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "SHGetFileInfoW")] public static extern nint SHGetFileInfo(string path, uint attributes, ref FileInfoData info, int size, uint flags);
    [DllImport("shell32")] public static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
    [DllImport("user32")] public static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] public static extern nint GetDC(nint window);
    [DllImport("user32")] public static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] public static extern bool DeleteObject(nint handle);
    [DllImport("gdi32", EntryPoint = "GetObjectW")] public static extern int GetObject(nint handle, int size, out BitmapData data);
    [DllImport("gdi32")] public static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] pixels, ref BitmapHeader header, uint usage);

    // ---- the identity of a window's app

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey(Guid format, uint id) { public Guid Format = format; public uint Id = id; }

    [StructLayout(LayoutKind.Sequential)]
    public struct PropVariant { public ushort Type; public ushort A, B, C; public nint Value, More; }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out PropVariant value);
    }

    [DllImport("shell32")] public static extern int SHGetPropertyStoreForWindow(nint window, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);
    [DllImport("ole32")] public static extern int PropVariantClear(ref PropVariant value);

    // ---- temperature, from the counters Windows keeps

    [StructLayout(LayoutKind.Explicit)]
    public struct CounterValue { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Value; }

    [DllImport("pdh", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")] public static extern int PdhOpenQuery(string? source, nint data, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")] public static extern int PdhAddEnglishCounter(nint query, string path, nint data, out nint counter);
    [DllImport("pdh")] public static extern int PdhCollectQueryData(nint query);
    [DllImport("pdh")] public static extern int PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);
    [DllImport("pdh")] public static extern int PdhCloseQuery(nint query);
}
