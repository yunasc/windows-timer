# Build, test and release

On Windows, run `dotnet build` at repository root to build the solution.

[Back to README](../README.md)

## Requirements

- Windows 10/11 x64
- Git and [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- PowerShell

The app is WPF and uses Windows APIs; a Windows desktop is required to exercise the native UI.

## Run from source

```powershell
git clone https://github.com/yunasc/windows-timer.git
cd windows-timer
dotnet run --project WindowsTimer
```

Source builds do not self-update.

## Run automated tests

```powershell
dotnet run --project TimerCore.Tests -c Release
```

These cover timing and warning transitions, daily/weekly budgets, PIN handling, session hold and recovery, activity classification and release metadata.

## Publish the standalone executable

```powershell
dotnet publish WindowsTimer/WindowsTimer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/windows-x64
```

Output: `artifacts/windows-x64/WindowsTimer.exe`. No separate .NET runtime is required on the target machine.

Run the published executable's native Windows smoke test:

```powershell
$log = Join-Path $PWD 'smoke-test.log'
$p = Start-Process -FilePath (Join-Path $PWD 'artifacts/windows-x64/WindowsTimer.exe') -ArgumentList @('--smoke-test', ('"' + $log + '"')) -PassThru -Wait
Get-Content $log
if ($p.ExitCode -ne 0) { throw 'Smoke test failed' }
```

The smoke test uses isolated temporary state, native WPF windows, synthetic game processes and injected timing/focus samples. It checks actual process actions, session lifecycle, checksum validation and backup creation. It does not replace interactive testing with actual games.

## Continuous integration and releases

[Build workflow](../.github/workflows/build.yml) runs tests, publishes the executable and runs Windows smoke tests on pushes and pull requests.

[Release workflow](../.github/workflows/release.yml) runs on main pushes that change application/core/release workflow files and manual dispatches. Documentation-only pushes do not publish an update. It calculates the next patch version from existing semantic Git tags, embeds it into the executable, runs tests and native smoke tests, then publishes the executable and `SHA256SUMS.txt` to [GitHub Releases](https://github.com/yunasc/windows-timer/releases). Re-running a tagged commit reuses the version. No extra release repository or personal access token is required.

The updater checks public Releases, verifies the asset SHA-256 digest, and preserves a backup. Authenticode signing is not configured. Full installed-binary replacement/restart and representative real-game validation remain manual checks.

See [technical documentation](parent-controls.md) for behavior and test scenarios; [original design notes](design.md) for historical architecture goals.
