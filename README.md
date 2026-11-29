# Windows Timer

A Windows gaming timer and entertainment activity tracker for families and anyone who wants to manage their screen time. Use it as a simple countdown, track time spent in games, or set daily and weekly gaming limits.

**[Download lightweight Windows Timer (x64)](https://github.com/yunasc/windows-timer/releases/latest/download/WindowsTimer-lite.exe)** (requires [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)) · [Standalone edition](https://github.com/yunasc/windows-timer/releases/latest/download/WindowsTimer.exe) · [All releases](https://github.com/yunasc/windows-timer/releases)

## What it does

- **Game time:** count time in the foreground game or run a regular countdown.
- **Calm sessions:** brief quiet reminders, a bounded finishing allowance within the agreed time, on-demand time check (Ctrl+Alt+T), voluntary ending and local session outcome statistics.
- **Family limits:** daily, weekly and session budgets, parent PIN, session recovery, and configurable actions when time runs out.
- **Activity statistics:** track games, including Minecraft, Roblox, Steam titles and custom builds, even without a timer. Optionally estimate YouTube activity.
- **Convenience:** system tray, optional Windows startup and automatic updates.

## Get started

1. Download the lightweight `WindowsTimer-lite.exe` if .NET 10 Desktop Runtime is installed, otherwise install the runtime once or download the compressed standalone `WindowsTimer.exe`.
2. Move it into a dedicated folder in your user account, such as `%LOCALAPPDATA%\Programs\WindowsTimer`, and double-click it.
3. Create a parent PIN and choose your games and limits. For statistics only, turn off **Turn on time limits** in Settings.

No app installer, GitHub account or administrator rights are needed for normal use. The standalone edition includes the runtime; the lightweight edition uses the shared runtime. Updates keep the installed edition.

[Installation and user guide](docs/installation.md) · [Build from source and run tests](docs/build.md) · [Technical documentation](docs/parent-controls.md)

> Early-stage application. Parental controls are app-level, not a tamper-proof Windows restriction. Exclusive fullscreen games may hide the overlay. Activity data stays on your computer.
