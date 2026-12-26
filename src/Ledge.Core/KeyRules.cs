namespace Ledge.Core;

public enum ShellAction { None, ToggleStart, ToggleClipboard, ToggleQuick, LaunchApp, SwitchOpen, SwitchNext, SwitchPrevious, SwitchClose, SwitchCancel, SwitchCommit }

/// <summary>What else has to be sent so Windows does not react to a key we have used.</summary>
public enum Mask { None, Key, KeyThenWinUp }

/// <param name="Swallow">The key must not reach Windows or the program in front.</param>
public readonly record struct KeyDecision(bool Swallow, ShellAction Action = ShellAction.None, Mask Mask = Mask.None, int Index = 0);

[Flags]
public enum Mods { None = 0, Win = 1, Alt = 2, Ctrl = 4, Shift = 8 }

/// <summary>Which shortcuts Ledge takes over. Everything is off until the user turns it on.</summary>
public sealed record KeyOptions(bool WinKey, bool WinV, bool WinA, bool AltTab);

/// <summary>
/// Decides what happens to every key press. It sees all typing, so it is a small state machine without
/// any Windows calls: it can be tested completely, and it keeps nothing of what was typed.
/// </summary>
public sealed class KeyRules
{
    private const int Tab = 0x09, Escape = 0x1B, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Delete = 0x2E, LeftWin = 0x5B, RightWin = 0x5C;

    private readonly HashSet<int> _swallowed = [];
    private bool _winAlone;

    public KeyOptions Options { get; set; } = new(false, false, false, false);
    public bool Switching { get; private set; }

    /// <param name="key">Virtual key code.</param>
    /// <param name="held">The modifiers that are really down right now, not counting this key. Asking Windows each time means a
    /// release we never saw, for example on the lock screen, cannot leave a modifier stuck.</param>
    public KeyDecision Next(int key, bool down, Mods held)
    {
        var isWin = key is LeftWin or RightWin;
        var isAlt = key is 0x12 or 0xA4 or 0xA5;

        // The program must not see a release for a press it never got.
        if (!down && _swallowed.Remove(key)) return new(true);

        if (isWin)
        {
            if (down)
            {
                // Key repeat arrives as more presses.
                if (!held.HasFlag(Mods.Win)) _winAlone = held == Mods.None;
                return default;
            }
            var open = _winAlone && Options.WinKey;
            _winAlone = false;
            // Windows opens its own Start when nothing came between press and release, so something has to.
            return open ? new(true, ShellAction.ToggleStart, Mask.KeyThenWinUp) : default;
        }
        if (down) _winAlone = false;

        if (Switching) return WhileSwitching(key, down, isAlt, held);
        if (!down) return default;

        if (key == Tab && Options.AltTab && (held & ~Mods.Shift) == Mods.Alt)
        {
            Switching = true;
            return Take(key, ShellAction.SwitchOpen, Mask.Key, held.HasFlag(Mods.Shift) ? -1 : 1);
        }
        if (held == Mods.Win)
        {
            if (key == 'V' && Options.WinV) return Take(key, ShellAction.ToggleClipboard, Mask.Key);
            if (key == 'A' && Options.WinA) return Take(key, ShellAction.ToggleQuick, Mask.Key);
            if (key is >= '1' and <= '9' && Options.WinKey) return Take(key, ShellAction.LaunchApp, Mask.Key, key - '1');
        }
        return default;
    }

    private KeyDecision WhileSwitching(int key, bool down, bool isAlt, Mods held)
    {
        if (isAlt && !down)
        {
            Switching = false;
            return new(false, ShellAction.SwitchCommit);
        }
        if (isAlt || key is 0x10 or 0xA0 or 0xA1 or 0x11 or 0xA2 or 0xA3) return default;
        if (!held.HasFlag(Mods.Alt))
        {
            // The release of Alt never got here.
            Switching = false;
            return new(false, ShellAction.SwitchCancel);
        }
        if (!down) return default;
        switch (key)
        {
            case Tab: return Take(key, held.HasFlag(Mods.Shift) ? ShellAction.SwitchPrevious : ShellAction.SwitchNext);
            case Right or Down: return Take(key, ShellAction.SwitchNext);
            case Left or Up: return Take(key, ShellAction.SwitchPrevious);
            case Delete: return Take(key, ShellAction.SwitchClose);
            case Escape:
                Switching = false;
                return Take(key, ShellAction.SwitchCancel);
            default: return Take(key, ShellAction.None);
        }
    }

    private KeyDecision Take(int key, ShellAction action, Mask mask = Mask.None, int index = 0)
    {
        _swallowed.Add(key);
        return new(true, action, mask, index);
    }
}
