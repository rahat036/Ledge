using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Ledge.Platform;

/// <summary>The icon in the notification area of Windows. A click opens the settings, a right click the menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private const int Callback = 0x8000 + 17;
    private const uint Id = 1;
    private static readonly uint ExplorerStarted = Native.RegisterWindowMessage("TaskbarCreated");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public int Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }

    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")] private static extern bool NotifyIcon(uint what, ref IconData data);
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "ExtractIconExW")] private static extern uint ExtractIconEx(string file, int index, out nint large, out nint small, uint count);

    private readonly HwndSource _window;
    private readonly Action _open, _menu;
    private readonly nint _large, _small;

    public TrayIcon(Action open, Action menu)
    {
        (_open, _menu) = (open, menu);
        ExtractIconEx(Environment.ProcessPath!, 0, out _large, out _small, 1);
        // Never shown, but a real window: only those hear that Explorer has started again.
        const int popup = unchecked((int)0x80000000);
        _window = new HwndSource(new HwndSourceParameters("Ledge icon", 0, 0) { WindowStyle = popup });
        _window.AddHook(OnMessage);
        Show();
    }

    private IconData Data() => new() { Size = Marshal.SizeOf<IconData>(), Window = _window.Handle, Id = Id, Tip = "", Info = "", InfoTitle = "" };

    private void Show()
    {
        const uint add = 0, message = 1, icon = 2, tip = 4;
        var data = Data();
        data.Flags = message | icon | tip;
        data.Callback = Callback;
        data.Icon = _small != 0 ? _small : _large;
        data.Tip = "Ledge";
        NotifyIcon(add, ref data);
    }

    private nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        const int leftUp = 0x202, rightUp = 0x205;
        if ((uint)message == ExplorerStarted) Show();
        else if (message == Callback && (int)l == leftUp) _open();
        else if (message == Callback && (int)l == rightUp) _menu();
        return 0;
    }

    public void Dispose()
    {
        const uint delete = 2;
        var data = Data();
        NotifyIcon(delete, ref data);
        _window.Dispose();
        if (_large != 0) Native.DestroyIcon(_large);
        if (_small != 0) Native.DestroyIcon(_small);
    }
}
