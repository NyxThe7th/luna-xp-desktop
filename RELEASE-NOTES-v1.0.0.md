# Windows XP v1.0.0

First public release of **Windows XP**—an original XP Luna Blue-style desktop shell for Windows 11 by **NyxThe7th**, built together with Claude, Codex, and Gemini.

## What's Inside
- **Classic Luna Blue Shell**: Taskbar, two-column Start menu, Explorer folder windows with task pane, Category View Control Panel, screen savers, boot splash, and Welcome screen—all with crisp original 96/120 DPI artwork.
- **XP ↔ Windows 11 Toggle**: Switch between the XP desktop and your normal Windows 11 desktop with a single click.
- **Taskbar Safety Watchdog**: A lightweight, low-priority watchdog automatically restores the Windows 11 taskbar if the app is ever force-closed.
- **Original Built-In Games**: Play **Comet Run** (pinball), **Klondike Solitaire**, and **Spades** (with classic "books" scoring) right from the desktop or *All Programs > Games*.

## Download & Run
1. Download the source archive (or clone the repo) and add your own wallpaper to the `Art\` folder.
2. Build `WindowsXP.exe` with the built-in .NET Framework 4 compiler (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` — see `README.md` for the exact command).
3. Run `WindowsXP.exe --test` to verify everything passes, then launch `WindowsXP.exe`.

## Notes
- **Safe by design**: Runs strictly as a normal user app—nothing in Windows is patched (no system files, services, boot, or security changes).
- **Original art only**: No Bliss wallpaper, Microsoft logos, sounds, or copyrighted assets are included.
- **Not affiliated with Microsoft.** "Windows" and "Windows XP" are registered trademarks of Microsoft Corporation.
