# Windows Timer

Local Windows gaming-session timer. The goal is predictable transitions rather than surprise interruption. This is an early prototype, not a tamper-resistant parental-control product.

## Build and run

Windows 10/11 with .NET 10 SDK:
```powershell
dotnet run --project WindowsTimer
dotnet run --project TimerCore.Tests
dotnet publish WindowsTimer -c Release -r win-x64 --self-contained true -o artifacts/windows-x64
```
The workflow builds a self-contained Windows x64 artifact and runs clock checks. No external runtime packages or network service are needed.

## Use

Select the actual game executable (not a launcher), choose a duration, and start. Foreground mode counts only while that executable owns the foreground window; manual mode counts regardless of foreground. Minimize to tray. Warnings use non-activating overlay, optional sound and tray notifications. Half, 10 min, 5 min, 1 min, 10 sec and expiry; short sessions start at the appropriate visual urgency. The last five minutes have orange edge gradients, the last minute red, optional gentle 0.5 Hz pulse in final ten seconds (off by default). At zero choose warn only (default), minimize, orderly close, or explicitly authorized force termination. History stays in LocalAppData/WindowsTimer/history.jsonl. No accounts, screen capture, keylogging or telemetry.

## Boundaries

- Tested clock behavior is separated from Windows adapters; actual overlay, process permissions, DPI, anti-cheat and fullscreen behavior need Windows integration testing.
- Exclusive fullscreen may obscure the overlay. Use borderless/windowed mode; sound/tray are fallback, not guaranteed notification delivery.
- Foreground is a proxy for play, not a measurement of gameplay. Menus/loading count; alternate tabs do not. Manual mode counts during alt-tab. Sleep is excluded by QueryUnbiasedInterruptTime; Windows lock pauses. Foreground sample interval 250 ms, both adjacent samples must qualify; gaps >2s are not inferred.
- Minimizing does not pause a game or prevent restoring it. CloseMainWindow may be ignored; Kill can lose data and is never the default. No process suspension or DLL injection. No system lockdown.
- No authenticated parent controls, restart recovery, game groups, browser tracking or multi-user profiles yet. History is editable by the current user. See [design](docs/design.md).
