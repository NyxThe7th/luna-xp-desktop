# Windows XP (Luna Blue Shell for Windows 11)

![3 AIs Built Windows XP - art by Gemini](docs/images/three-ais-built-windows-xp.png)

> **Made by NyxThe7th** with Claude, Codex and Gemini.

**Watch how it was made:** [3 AIs Built a Windows XP Desktop for Windows 11](https://youtu.be/aWROut2kn3I)

An original Windows XP Luna Blue-style desktop companion and shell overlay for Windows 11, built as a single-file C# 5 / .NET Framework 4 WPF application (`WindowsXP.exe`) with original games: **Comet Run** pinball and **Klondike Solitaire** built in, plus **Spades** as a separate `Games\Spades\Spades.exe`.

Runs strictly as a normal user-mode app: **nothing in Windows is patched**—no system file edits, no background services, and no security or boot changes.

## Screenshots

![Desktop](docs/screenshots/desktop.png)
![Start menu and Explorer](docs/screenshots/start-explorer.png)
![Games](docs/screenshots/games.png)

## Features

- **Taskbar & Two-Column Start Menu**: Classic Luna Blue taskbar, Start pill, Quick Launch, system tray, and two-column Start menu.
- **Explorer & Category Control Panel**: Folder windows with Luna chrome, collapsible task pane, toolbar, and Category View Control Panel.
- **Boot Splash, Welcome Screen & Screen Savers**: Post-sign-in startup splash, XP-style Welcome screen, and classic screen savers.
- **Original Built-In Games**: **Comet Run** (pinball), **Klondike Solitaire**, and **Spades** (available on the desktop and under *All Programs > Games*).
- **One-Click Desktop Toggle**: Switch instantly between the XP desktop and your normal Windows 11 desktop at any time.
- **Taskbar Safety Watchdog**: A lightweight, low-priority watchdog automatically restores the native Windows 11 taskbar if `WindowsXP.exe` is ever force-closed.
- **High-DPI Art**: Crisp original PNG assets tuned for both 96 DPI (100%) and 120 DPI (125%) scaling.

## Requirements

- Windows 11 (or Windows 10) with the built-in **.NET Framework 4.x** (`v4.0.30319`)
- No NuGet packages, Visual Studio, or administrator privileges required
- Your own desktop wallpaper image (not bundled)

## Build

Compile directly with the built-in .NET Framework 4 C# compiler (`csc.exe`), then run the built-in self-test before launching:

```bat
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF

"%CSC%" /nologo /target:winexe /optimize+ /out:WindowsXP.exe ^
  /r:"%WPF%\PresentationCore.dll" ^
  /r:"%WPF%\PresentationFramework.dll" ^
  /r:"%WPF%\WindowsBase.dll" ^
  /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  WindowsXP.cs

WindowsXP.exe --test

```n
Build Spades (from `Games\Spades`):

```bat
"%CSC%" /nologo /target:winexe /optimize /define:GITHUB_BUILD /out:Spades.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll Spades.cs
```

## Run & Toggle

* **Launch**: Run `WindowsXP.exe` from its folder (for example, `start "" /D C:\XP-Makeover C:\XP-Makeover\WindowsXP.exe`).
* **Switch back to Windows 11**: Use the one-click **XP / Windows 11** toggle in the Start menu or taskbar to hide/restore the XP shell and bring back the standard Windows 11 desktop immediately.
* **Force-close recovery**: If the app crashes or is ended via Task Manager, the low-priority watchdog restores the Windows 11 taskbar automatically.

## Uninstall

Because no system files or services are modified, uninstalling takes two steps:

1. Exit `WindowsXP.exe` (or toggle back to Windows 11).
2. Delete the application folder (e.g., `C:\XP-Makeover`) and remove its shortcut from `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup` if you added one.

## Artwork & Trademark Notice

All UI sprites, icons, and game graphics in this repository were drawn originally with AI assistance. This repository **does not** include the Bliss wallpaper, Microsoft sounds, Windows logos, or any copyrighted Microsoft assets—supply your own wallpaper in the `Art\` folder.

**Not affiliated with Microsoft.** "Windows" and "Windows XP" are registered trademarks of Microsoft Corporation. This is an independent, non-commercial nostalgia project.

## License

Released under the [MIT License](LICENSE). Copyright (c) 2026 NyxThe7th.

---
<sub>Made by NyxThe7th with Claude, Codex and Gemini.</sub>
