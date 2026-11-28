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
