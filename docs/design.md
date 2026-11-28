# Design: gaming sessions

> Historical initial design notes. Some prototype limitations listed below have since been addressed. For current behavior see [parent controls](parent-controls.md), [installation](installation.md) and [build/testing](build.md).

## Product and child experience
The child sees the agreed duration before starting. Avoid shame, surprise and loud alarms. Half-time notification is informational; 10 minutes prompts a final match; 5 minutes shows a persistent orange perimeter and readable timer; 1 minute red and save reminder; 10 seconds optionally modulates red opacity at 0.5 Hz, no strobe, static by default. Never rely on color alone. Warnings must not steal focus or consume clicks. At expiration use a calm message and the predetermined action. Any grace period must be explicit, bounded and logged; no automatic indefinite extensions. Offer finish-early. Parent settings in production need OS-authenticated access; prototype controls are deliberately unrestricted.

## Time semantics
Two clocks: budget consumed and wall-clock session start/end. Foreground sampling of selected executable via GetForegroundWindow / GetWindowThreadProcessId, matching full path, is a proxy for real play. Count menus/loading/AFK in the game to avoid penalizing controller-only play or allowing cutscene/idle loopholes. Manual mode charges elapsed awake unlocked time regardless of active program. Explicit pause is separate. Switches, lock, sleep, crashes, multiple monitors, launchers, child processes and controller-only games need tests. Production: event-driven foreground hook with periodic reconciliation; game groups by configured executable identity; no recording of keystrokes or window titles. Persist checkpoints with atomic replacement, recover without silently granting a new budget; use monotonic elapsed and UTC timestamps for display only. Do not double count simultaneous games. Daily totals should split intervals by local midnight, including DST. Prototype totals attribute whole sessions to their starting date.

## Enforcement
Warn only by default; minimize selected game window; request orderly close; optional force kill after explicit parent selection. Do not silently escalate on failure. Process identity must be validated (path, session, PID, creation time/handle), and never kill unrelated launchers or system processes. Close is asynchronous; production must check exit, display failure and allow parent override. Minimization is not pause, especially multiplayer. Generic suspend via thread APIs risks deadlock, online timeout and anti-cheat; do not offer as a universal safe action. A future adapter may support game-native pause/save, then minimize for explicitly supported offline games. Strong enforcement is a separate project: standard child Windows account, OS-supported parental restrictions and authenticated settings; no stealth, disabling Task Manager, injection, driver, or blocking emergency OS interaction. Monitor re-launch only through explicit parent policy.

## Implementation
WPF/.NET 10; separate pure clock; separate Windows adapter; overlay layered topmost no-activate click-through window on active monitor, physical monitor bounds and per-monitor DPI; normal foreground game keeps keyboard/mouse. Overlay does not intercept game rendering or input. Exclusive fullscreen can bypass desktop composition. No guarantee that anti-cheat products accept every overlay; verify with representative games and never bypass them. Sound and tray notifications are fallback; Windows focus assist may suppress notifications. Standard user, no admin manifest. No global input hooks, no DLL injection. Local JSONL history; production SQLite with atomic session checkpoints, per-profile reporting and retention. Keep UI simple: timer, game, budget, state, time progress, controls, history. Parent/child UI separation planned.

## Acceptance checks
- 60-minute and short sessions, all threshold crossings, pause/resume, extension, expiry once, delayed ticks; timer core executable tests included.
- Alt-tab to browser, return to game, controller-only play, game menus/loading, game exits/reopens, Windows lock/unlock, sleep/wake, time adjustment.
- Two screens at different DPI, screen move/unplug, windowed/borderless/exclusive fullscreen, HDR, high refresh, controller/mouse click-through, no focus stealing.
- Test close accepted/ignored, process exit before action, inaccessible elevated process, multiple matching game instances; no action on a different executable.
- Verify history survives normal restart; crash recovery is not implemented. No network activity; verify performance while gaming (CPU/GPU frame-time), sign release binaries in production.
- Reduced motion static mode, sound off, high contrast, readable countdown; observe actual family use and adjust warning wording/timing without increasing pressure.

## Desktop UI
Compact light Windows desktop layout, four pages (Timer, Activity, Games, Settings), native window chrome, neutral surfaces and a single blue accent. PIN-gated management, separate timer and budget, searchable game discovery, styled dialogs. No webview or external UI framework.
