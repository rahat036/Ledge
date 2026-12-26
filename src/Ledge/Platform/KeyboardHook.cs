using System.Runtime.InteropServices;
using Ledge.Core;
using static Ledge.Platform.Native;

namespace Ledge.Platform;

/// <summary>
/// Passes every key press through <see cref="KeyRules"/>. It has a thread of its own, because Windows makes all
/// typing wait for the answer and drops a hook that is slow. Nothing that is typed is stored or logged.
/// </summary>
internal sealed class KeyboardHook : IDisposable
{
    // Marks key presses we made ourselves, so they are not looked at again.
    private const nint Ours = 0x4C454447;
    private const int HighBit = 0x8000;

    private readonly KeyRules _rules = new();
    private readonly Action<ShellAction, int> _act;
    private readonly HookProc _callback;
    private readonly ManualResetEventSlim _ready = new();
    private nint _hook;
    private uint _thread;

    /// <param name="act">Called on the hook's thread, so it must return at once.</param>
    public KeyboardHook(KeyOptions options, Action<ShellAction, int> act)
    {
        _rules.Options = options;
        _act = act;
        _callback = OnKey;
        new Thread(Run) { IsBackground = true, Name = "Keyboard", Priority = ThreadPriority.Highest }.Start();
        _ready.Wait();
    }

    private void Run()
    {
        const int lowLevelKeyboard = 13;
        _thread = GetCurrentThreadId();
        _hook = SetWindowsHookEx(lowLevelKeyboard, _callback, GetModuleHandle(null), 0);
        _ready.Set();
        while (GetMessage(out _, 0, 0, 0) > 0) { }
        UnhookWindowsHookEx(_hook);
    }

    private nint OnKey(int code, nint w, nint l)
    {
        if (code != 0) return CallNextHookEx(_hook, code, w, l);
        var data = Marshal.PtrToStructure<KeyboardHookData>(l);
        if (data.Extra == Ours) return CallNextHookEx(_hook, code, w, l);

        const uint released = 0x80;
        var key = (int)data.Key;
        var decision = _rules.Next(key, (data.Flags & released) == 0, Held(key));

        if (decision.Mask != Mask.None) Send(decision.Mask, (ushort)key);
        if (decision.Action != ShellAction.None) _act(decision.Action, decision.Index);
        return decision.Swallow ? 1 : CallNextHookEx(_hook, code, w, l);
    }

    private static Mods Held(int except)
    {
        bool Down(int key) => key != except && (GetAsyncKeyState(key) & HighBit) != 0;
        var held = Mods.None;
        if (Down(0x5B) || Down(0x5C)) held |= Mods.Win;
        if (Down(0xA4) || Down(0xA5)) held |= Mods.Alt;
        if (Down(0xA2) || Down(0xA3)) held |= Mods.Ctrl;
        if (Down(0xA0) || Down(0xA1)) held |= Mods.Shift;
        return held;
    }

    private static void Send(Mask mask, ushort key)
    {
        // No keyboard has this key and no program reacts to it, but Windows sees that something was pressed.
        const ushort nothing = 0xE8;
        const uint up = 2, extended = 1;
        List<Input> inputs = [Press(nothing, 0), Press(nothing, up)];
        if (mask == Mask.KeyThenWinUp) inputs.Add(Press(key, up | extended));
        SendInput((uint)inputs.Count, [.. inputs], Marshal.SizeOf<Input>());
    }

    public static void SendNothing() => Send(Mask.Key, 0);

    private static Input Press(ushort key, uint flags) => new() { Type = 1, Key = new KeyInput { Key = key, Flags = flags, Extra = Ours } };

    /// <summary>Presses a key that not every keyboard has, such as Play.</summary>
    public static void SendKey(ushort key)
    {
        const uint up = 2, extended = 1;
        SendInput(2, [Press(key, extended), Press(key, up | extended)], Marshal.SizeOf<Input>());
    }

    /// <summary>Types Ctrl+V into whatever has the focus.</summary>
    public static void SendPaste()
    {
        const ushort control = 0xA2, v = 0x56;
        SendInput(4, [Press(control, 0), Press(v, 0), Press(v, 2), Press(control, 2)], Marshal.SizeOf<Input>());
    }

    public void Dispose()
    {
        const uint quit = 0x12;
        PostThreadMessage(_thread, quit, 0, 0);
    }
}
