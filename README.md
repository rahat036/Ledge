<p align="center"><img src="docs/logo.png" width="112" alt="The Ledge logo: an L made of two glass bars"></p>

# Ledge

A desktop shell for Windows 11: a bar of floating glass islands, and panels that open from it. Written in C# with WPF on .NET 10.

![The bar with the home panel open](docs/Home_Rezwanur.png)

> **State: 0.9.** Ledge runs on Windows 11, but has not been tried on many different computers yet. On its first start it changes nothing
> about Windows and asks how you want to use it. If something goes wrong, `Ledge.exe --restore` brings the taskbar back.

*The pictures show demo data (`Ledge.exe --demo`).*

## What it does

- **Bar:** pinned and running apps, processor and memory, weather, volume, battery and clock. It sits at the bottom or the top, on every
  screen if you like, and steps aside for full-screen programs.
- **Player:** cover, title, previous, play and next right on the bar, for Spotify, YouTube in a browser and any other player that tells Windows what it plays. A click opens a large
  one. The mouse wheel changes the volume.
- **Now:** the most pressing thing: a reminder, the running timer, the next event or your to-dos.
- **Home panel:** player controls, timer, weather with the hours ahead, calendar and to-dos. “Dentist tomorrow at 3pm” becomes an event.
- **Start and search:** apps, files and the web, with answers while you type (see below).
- **Clipboard history:** texts, links, colours, pictures and files. Enter pastes into the window you came from.
- **Alt+Tab** with live previews, most recently used first.
- **Quick settings:** Wi-Fi, Bluetooth, volume (for each app too), laptop brightness, system load and temperature where Windows reports one.
- Movement everywhere: icons swell around the pointer, islands lift, clicks ripple, panels open part by part. One switch turns it off, and it
  is off when Windows is told to show no animations.
- Rounded glass islands that take their colours from the wallpaper, light that follows the pointer, dark and light theme, keyboard control. A plain look is
  one click away in the settings.

![Start and search](docs/start.png)
![The player](docs/player.png)
![Light theme](docs/light.png)

### Things to type into search

| Type | Get |
|---|---|
| `12*(3+4)`, `20% of 50` | the result |
| `20 c in f`, `5 miles to km` | the conversion |
| `weather Vienna`, `temperature` | the weather there, or at your place |
| `timer 10 tea`, `timer 1h30m` | a timer |
| `todo buy milk`, `event dentist friday 9:30` | a to-do or an event |
| `gh wpf`, `learn entra id`, `nuget serilog`, `yt lo-fi`, `wiki danube`, `maps graz` | a search on that site |

### Keys

Each is off until you turn it on, and can be handed back to Windows in the settings.

| Keys | |
|---|---|
| Win | Start and search |
| Win+1 … Win+9 | that app on the bar |
| Win+V | clipboard history |
| Win+A | quick settings |
| Alt+Tab | windows; arrows move, Delete closes, Esc cancels |

## Getting it

Download `LedgeSetup.exe` from the releases page and run it. It installs into Program Files, so Windows asks for an administrator, and running a
newer one updates Ledge. You need Windows 11 on x64. `Ledge.zip` on the same page is the same program without an installer.

Until the releases are signed, Windows asks before it starts them, and Smart App Control blocks them. See the [code signing policy](CODE-SIGNING.md). Every
release is scanned with Microsoft Defender and installed, used and removed on a real Windows before it is published. `SHA256SUMS.txt` has the sums
of both files. What a virus scanner may ask about is explained in [SECURITY.md](SECURITY.md), and what is sent where in [PRIVACY.md](PRIVACY.md).

To end Ledge, right-click the bar or its icon in the notification area and choose *Quit Ledge*. To remove it, use *Installed apps* in the
Windows settings.

```
Ledge.exe                 start
Ledge.exe --open <panel>  start, home, media, clipboard, quick, settings or about
Ledge.exe --restore       bring the Windows taskbar back
Ledge.exe --quit          end the running copy
Ledge.exe --demo          made-up data; nothing is read or saved
```

## AI, if you want it

Off until you turn it on in the settings. It runs on your computer with [Microsoft Foundry Local](https://learn.microsoft.com/azure/foundry-local/), needs
no account, and works without internet once it is there. It needs about 2 GB of memory for commands and 3.5 GB for texts, while it is in use.

- **Ask in your own words.** Type a sentence into Start: "remind me to call Anna tomorrow at 3", "it is too loud", "Timer 5 Minuten". Ledge shows what
  it understood, and nothing happens before you press Enter. It can add to-dos, events and timers, control music, sound, brightness and the theme,
  open apps, look up the weather, search the web, and answer short questions. There is nothing else it can do.
- **Texts you copied.** Summarise, translate or correct them in the clipboard panel. This is a second model that you add separately.

The installer contains none of this. Turning AI on downloads the engine (about 18 MB, from nuget.org, checked against fixed SHA-256 sums) and a model
(Qwen 2.5 1.5B, 1.8 GB; Qwen 3 1.7B for texts, 1.4 GB; both Apache 2.0). They are kept in `%LOCALAPPDATA%\Ledge\ai`, and the settings and the
uninstaller delete them. The model runs in a process of its own that ends after five minutes without a question.

These are small models. They get things wrong, above all in longer texts, so check names, dates and amounts. What you type stays on your computer;
Foundry Local itself may still report to Microsoft that it was started. 8 GB of memory are needed, and the Visual C++ runtime, which most computers have.

## Your taskbar comes back

- What the taskbar was like is written down before it is hidden.
- A second process waits for the first. When Ledge ends in any way, even if it is killed, that process restores the taskbar.
- If both are gone, the next start or `Ledge.exe --restore` does it.
- No system files are changed, nothing is injected into other programs, and no administrator rights are needed.

## Privacy

There is no telemetry, no account and no update check. Ledge goes online for the weather only, once you choose a place or search for one: the
name you type and rough coordinates go to [Open-Meteo](https://open-meteo.com). Web searches open in your browser.

- The clipboard history is encrypted with your Windows account (DPAPI) and stays on your computer. What password managers mark as private is
  left out. It can be turned off.
- If you turn on shortcuts, a keyboard hook sees every key press in order to recognise them. Nothing that is typed is stored or logged. The
  rules are in [`KeyRules.cs`](src/Ledge.Core/KeyRules.cs), with tests.
- The log in the data folder holds error types and stack traces, not what you typed, copied or searched for.

## Known limits

- Beside the Windows taskbar the bar floats over other windows. Space is kept free for it only when it replaces the taskbar.
- Some browsers do not tell Windows what they play. For YouTube, Ledge then presses the buttons of the page itself, through the interface made for screen readers. The YouTube tab has to be the one its window shows, and there is no cover or position.
- Icons of background programs stay with Windows. The arrow on the bar shows the real taskbar below it; press it again, or wait a little, and it goes away.
- Notifications are still shown by Windows.
- Virtual desktops and Win+Tab stay with Windows.
- Brightness works for laptop screens, not for monitors on a cable.
- Windows keeps keys from normal programs while a program that runs as administrator is in front, so the shortcuts do nothing there.
- Events are local. Calendars from Outlook or Google are not read.
- Files are found where the Windows search index covers them.

## Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet test tests/Ledge.Core.Tests
dotnet run --project src/Ledge -- --demo
dotnet publish src/Ledge -c Release --self-contained true -o publish
ISCC installer\Ledge.iss
```

The last line builds the installer and needs [Inno Setup 7](https://jrsoftware.org/isinfo.php).

| | |
|---|---|
| `src/Ledge.Core` | search, parsing, storage and keyboard rules; no Windows calls, unit-tested |
| `src/Ledge/Platform` | taskbar, windows, keyboard, media, sound, clipboard, system load |
| `src/Ledge/UI` | the bar, the panels, theme and icons |
| `installer` | the script for `LedgeSetup.exe` |

To make a release, set `Version` in `Directory.Build.props` and push a tag such as `v0.10.1`. GitHub Actions tests, builds and publishes it.

## Developer

**Rezwanur Rahman**<br>
Microsoft Most Valuable Professional (Microsoft MVP) – Microsoft Foundry<br>
Innsbruck, Austria

## Licence

[MIT](LICENSE). Weather data by [Open-Meteo](https://open-meteo.com), CC BY 4.0. Ledge is an independent project, not affiliated with or
endorsed by Microsoft. Windows is a trademark of Microsoft.
