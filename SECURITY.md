# Security

Please report a weakness privately with **Report a vulnerability** on the Security page of this repository, not in a public issue. Only the newest
release gets fixes.

## What Ledge does that a virus scanner may ask about

Ledge replaces parts of the Windows desktop, and some of what it needs is also used by unwanted programs.

| What | Why | Where |
| --- | --- | --- |
| A low-level keyboard hook | Win, Win+V, Win+A and Alt+Tab, each only if you turn it on | `src/Ledge/Platform/KeyboardHook.cs` |
| Hides the Windows taskbar | Only if you choose it. A second process brings it back, even after a crash | `src/Ledge/Platform/Taskbar.cs` |
| Watches the clipboard | The clipboard history, which can be turned off | `src/Ledge/Platform/ClipboardWatcher.cs` |
| Starts with Windows | An entry under `HKCU\...\Run`, if you choose it | `src/Ledge/Shell.cs` |
| Reads buttons of a YouTube page | Play and pause in browsers that do not report to Windows | `src/Ledge/Platform/PageButtons.cs` |
| Downloads program files | Only when you turn AI on: Microsoft's own files, checked against SHA-256 sums that are part of the source | `src/Ledge/Ai/AiFiles.cs` |

It does not run as administrator (only the installer does), changes no firewall rule, opens no port, and turns off no protection.

If a scanner reports Ledge, do not add an exception. Compare the file with `SHA256SUMS.txt` of the release and open an issue with the name of the detection.
