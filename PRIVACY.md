# Privacy

Ledge has no account, no advertising and no telemetry. Nothing is sent to its developer.

## What stays on your computer

Everything Ledge remembers is in `%LOCALAPPDATA%\Ledge`: settings, to-dos, events, the clipboard history (encrypted for your Windows account) and a small
error log without anything you typed or copied. The uninstaller asks whether to delete it.

- **Clipboard history** keeps the texts and pictures you copy. What password managers mark as private is left out. You can turn it off in the settings.
- **The keyboard hook** looks only for the shortcuts you turned on. What you type is neither stored nor sent.
- **YouTube:** if a browser does not report to Windows what it plays, Ledge reads the names of the buttons on the YouTube page in its window, to press
  play or pause for you. Nothing of it is kept.

## What is sent, to whom, and how to prevent it

| When | To whom | What | How to prevent it |
| --- | --- | --- | --- |
| You choose a place for the weather, or search for the weather somewhere | open-meteo.com | The name or coordinates of the place, and your IP address | Do not choose a place |
| You choose a web search or a web address | The site you chose, in your browser | What you typed | Do not choose that line |
| You turn AI on | nuget.org and Microsoft's model servers | A request for the files, and your IP address | Leave AI off, which it is at first |
| AI runs | Microsoft | Foundry Local may report that it was started. Ledge switches off what can be switched off. Your questions and texts are not sent | Leave AI off |

Policies of these services: [Open-Meteo](https://open-meteo.com/en/terms), [Microsoft](https://privacy.microsoft.com/privacystatement).
