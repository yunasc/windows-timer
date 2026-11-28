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
Every successful main release workflow publishes v0.0.<workflow run number> as a single self-contained x64 executable. Download WindowsTimer.exe from Releases into a writable dedicated folder (e.g. LocalAppData/Programs/WindowsTimer); run it there. The parent can configure automatic updates and the GitHub fine-grained read-only token (Contents: Read on this repository only) in Parent settings; stored in Windows Credential Manager. Public releases need no token. Check at startup/each six hours when idle; download from GitHub API and check SHA-256 asset digest, then replace and restart when no session is active, retaining previous executable as .backup. No signing certificate configured; integrity relies on authenticated GitHub/TLS and repository trust. Source builds do not auto-update. Actual replacement/restart and credentials require Windows integration tests. No active-session interruption.
