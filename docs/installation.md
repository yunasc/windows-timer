# Installation and user guide

[Back to README](../README.md)

## Install on Windows

Windows 10 or 11, x64. Windows Timer is a portable executable, not an MSI or setup wizard. The lightweight edition uses the shared .NET 10 Desktop Runtime; install it once if needed with `winget install Microsoft.DotNet.DesktopRuntime.10`. The standalone edition bundles a compressed runtime and requires no separate .NET installation. Neither edition requires administrator privileges for normal use.

1. [Download lightweight WindowsTimer-lite.exe](https://github.com/yunasc/windows-timer/releases/latest/download/WindowsTimer-lite.exe) or [compressed standalone WindowsTimer.exe](https://github.com/yunasc/windows-timer/releases/latest/download/WindowsTimer.exe).
2. In File Explorer, enter `%LOCALAPPDATA%\Programs` in the address bar (create the Programs folder under LocalAppData if it does not exist). Create a folder named `WindowsTimer`.
3. Move the downloaded file into that folder. Keep the original filename so automatic updates can replace it. Install only one edition in the folder.
4. Double-click the executable. Create a parent PIN of 6–12 digits and repeat it to confirm.

The file is currently unsigned. Windows may show a SmartScreen warning. Verify that it came from this project's GitHub Releases and optionally compare its SHA-256 with the checksum published there. Do not ignore a security warning if the file or its origin is unexpected.

## Set up gaming limits

Press **Unlock** under Parent access and enter your PIN. On the **Settings** page, choose the limits per day, per week and the usual session length, then choose how play time is counted:

- **Only while an approved game is on screen:** only approved games in the foreground consume the session allowance. Switching between approved games does not reset it.
- **Nonstop from the moment a session starts:** elapsed awake, unlocked time counts regardless of the foreground application.

On the **Games** page, use **Find games on this PC** or **Add by file** to approve the actual game process, rather than its launcher. The list is grouped into **Open right now**, **Games** and **Other programs**, so the easiest way is to start the game first and pick it from the top. Installers, updaters and crash reporters are left out. Type the name the timer should show, then press **Add game** (or double-click the game). For Minecraft: Java Edition, pick **Minecraft: Java Edition** at the top of the list: it works with TLauncher and any other launcher, with or without mods. Other Java games may need a distinct main class or JAR argument. Enable **Start a session by itself when an approved game opens** to start sessions automatically. Alternatively, pick a game and a length on the **Timer** page (for example **30 min**) and press **Start session**. Up to the usual length anyone can start a session; a longer one asks for the parent PIN. Automatic sessions use the usual length.

Under **When time runs out**, choose: just show a reminder, minimize the game, ask the game to close, or force the game to quit. Forcing the game to quit may lose unsaved progress. Press **Save changes**. You can optionally enable a sound with each reminder, a gentle pulse in the last 10 seconds, and dimming the game screen when time is up.

Warnings appear at half-time and near the end. Once a session expires or is finished early, a new one requires the parent: press **Start session** on the Timer page and enter the PIN, or use **Allow another session** in Settings. Otherwise it waits until the next local day. Remaining daily and weekly limits still apply. The week begins on Monday.

The notice does not lock the entire computer. Other applications remain usable; when an approved game returns to the foreground, the configured restriction applies again while its hold or budget limit remains. Warn only does not stop play.

## Track activity without restrictions

For personal use, open Settings, turn off **Turn on time limits**, leave **Keep activity statistics** enabled, and press **Save changes**. Windows Timer records recognized foreground entertainment activity independently of the session timer.

Minecraft Java/Bedrock, Roblox, Battlefield 2142, Steam installations and explicitly approved games can be recognized. For custom builds, use **Add folder** under Game build folders to group binaries in a dedicated directory. These folder rules do not authorize process termination.

YouTube tracking is optional and estimated from the active browser window title. It cannot reliably distinguish paused video from playback. Video titles, URLs and browsing history are not saved. YouTube can optionally share the controlled time budget; only warnings are applied to the browser.

## Keep the app running

Use **To tray** or close the main window to hide it. Double-click the tray icon to reopen it. Enable **Start with Windows** in Parent settings and save if you want tracking to start automatically at login. To exit the application, use the parent-protected tray or dashboard action.

The app cannot track time while it is not running. Lock and sleep periods do not count as gameplay. Activity statistics and settings are local to the Windows user account.

## Updates

Automatic updates are enabled by default. Windows Timer checks public GitHub Releases while idle, verifies the downloaded file against its SHA-256 digest, and replaces and restarts the executable outside an active timer session or recognized entertainment activity. The old executable is retained with a `.backup` suffix. Updates select the same edition (standalone or lightweight), so existing standalone installations do not acquire a new runtime prerequisite. To switch editions, exit the app and replace the old executable manually; if Windows startup is enabled, toggle it off/on in Settings to refresh the executable path.

You can also use **Check for updates** in Parent settings. If an update fails, exit the application and manually replace the executable with a fresh download. Keep its original filename and writable folder. Settings, PIN and statistics are stored separately and survive executable replacement.

Version 0.0.1 used an optional GitHub token. The repository is now public; if an obsolete token causes an update error, clear it in the old settings or update manually once.

## Uninstall

Turn off **Start Windows Timer when Windows starts**, save, and press **Quit Windows Timer** in Settings. Delete the executable folder. To also remove all stored settings, PIN, statistics and staged updates, delete `%LOCALAPPDATA%\WindowsTimer` (this is irreversible; back it up first if needed). If you configured the old release with a GitHub token, remove its `WindowsTimer.GitHubReleaseRead` entry from Windows Credential Manager.

## Important limits

This is not a tamper-proof parental-control service. The same Windows user can stop the process or modify its local files. Unknown games require recognition or registration; an elevated game can refuse a close request. Exclusive fullscreen, multiple displays and anti-cheat compatibility vary. See [technical documentation](parent-controls.md) for details.

## Calm sessions

Calm mode is the default for new sessions. The finishing allowance (5 minutes by default, configurable from 0 to 15 minutes) is part of the chosen session and daily/weekly limit, not extra play time. Short sessions reserve at most one third of their available duration. Brief quiet planning and finishing cues replace a persistent countdown, alarm colours, sound and full-screen dimming. Press **Ctrl+Alt+T** to see a four-second snapshot of remaining time, or check the Timer page or tray menu. After saving and finishing a round, press **Ctrl+Alt+F**, **I'm done**, or Finish session in the tray to end voluntarily. If another program owns a shortcut, use the tray/dashboard. The existing expiry action still applies. The reserve, phase and consumption survive ordinary restart and state backup recovery. Activity shows self-ended sessions, sessions that reached the limit (including how many had enforcement configured), other endings and finishing time used. It does not claim that a process was actually closed or that a child actually stopped playing. The app cannot detect arbitrary games' natural round boundaries. Existing in-progress sessions keep their saved policy; new sessions use the new settings.
