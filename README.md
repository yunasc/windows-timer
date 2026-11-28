# Windows Timer

Local Windows gaming-session timer for predictable transitions. Early cooperative parental-control prototype.

## Build
Windows 10/11 with .NET 10 SDK:
```powershell
dotnet run --project WindowsTimer
dotnet run --project TimerCore.Tests
dotnet publish WindowsTimer -c Release -r win-x64 --self-contained true -o artifacts/windows-x64
```
GitHub Actions runs tests and publishes a self-contained artifact.

## Use
First launch: create a parent PIN. Unlock Parent access to set daily, weekly and session limits, approved games, startup, warning and expiration behavior. Discover installed candidates or browse to the actual game binary. For Java register a distinctive exact main-class or JAR argument, never the entire command line. Auto-start approved games or choose one manually. The dashboard shows countdown, budget, weekly chart, per-game totals and history. Windows startup is optional.

Orange edge overlay at 5 minutes, red at 1 minute, optional gentle pulse at 10 seconds. Foreground timing measures approved games, including menus; manual timing counts awake unlocked time. Switching approved games shares the same session allowance. At zero, show completion notice and apply configured action. Warn-only does not prevent continued play. Overtime is recorded while an approved game stays in the foreground after expiration.

## Scope and limitations
See [parent controls, budgets and recovery](docs/parent-controls.md). Local PIN gates the interface, not Windows itself; local account can edit state, kill app or bypass it. Exclusive fullscreen can obscure overlay. Not a game suspension utility. No telemetry or network service. Actual Java/WMI, Steam discovery, overlay, DPI and process behavior require Windows testing.

## Releases and automatic updates
Every successful main release workflow publishes the next patch version (derived from existing Git tags) as a single self-contained x64 executable and SHA256SUMS.txt. Download [WindowsTimer.exe](https://github.com/yunasc/windows-timer/releases/latest/download/WindowsTimer.exe) into a writable dedicated folder (e.g. LocalAppData/Programs/WindowsTimer); run it there. Automatic updates are enabled by default and configurable in Parent settings. No GitHub account, PAT, extra repository or registry is required. The app checks public GitHub Releases at startup and every six hours when idle, verifies the GitHub asset SHA-256 digest and replaces/restarts only outside an active timer session or recognized entertainment activity. The previous binary is retained as .backup. No signing certificate configured; integrity relies on GitHub/TLS and repository trust. Source builds do not auto-update. CI runs the published executable's smoke test, including real WPF window creation, state persistence and checksum verification. Actual replacement/restart requires Windows integration testing. Existing v0.0.1 installations already use this repository's release API and can update without a token now that it is public; if an obsolete token causes authentication failure, clear it in the old Parent settings or install the latest executable manually. Local state is preserved.

## Entertainment tracking (no timer required)
Disable Enforce limits in Parent settings for free-play tracking. The independent Entertainment section shows foreground activity totals regardless of whether a timer is active. Minecraft Java title or known class, Bedrock executable/package, Roblox game executable, Battlefield 2142/recomp, registered games, and custom game build folders are recognized. Register unfamiliar games or dedicated build directories; unknown EXEs are not universally identifiable. Folder rules are statistics-only and never used to terminate processes. YouTube is an optional browser-title heuristic, not verified video playback; it can optionally share the budget, with warnings only for the browser. No video titles, URLs or browser history are stored. No tracking when the app is not running. Local per-user state and per-day aggregates. Foreground-only sampling excludes lock/sleep and long ambiguous gaps; background media/paused video cannot be measured accurately.

Steam installed game folders are also recognized for foreground statistics without manual approval; catalog refreshes periodically. Launcher/helper processes inside a game folder may be counted, so these are estimates. Explicit custom build folders take priority over generic names. Automatic limits and process termination still require approved exact game rules (or optional YouTube warn-only budget).
