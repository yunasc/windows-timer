using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsTimer;

internal static class Native
{
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] internal static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW")] internal static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
    [DllImport("kernel32.dll")] private static extern bool QueryUnbiasedInterruptTime(out ulong ticks);

    internal static TimeSpan Now()
    {
        if (!QueryUnbiasedInterruptTime(out var ticks))
            throw new InvalidOperationException("Windows monotonic clock unavailable.");
        return TimeSpan.FromTicks((long)ticks);
    }

    internal static string? ForegroundPath(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0) return null;
        try { using var p = Process.GetProcessById((int)pid); return p.MainModule?.FileName; }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException) { return null; }
    }

    internal static bool Matches(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    internal static Screen ScreenFor(IntPtr hwnd) =>
        hwnd == IntPtr.Zero ? Screen.PrimaryScreen! : Screen.FromHandle(hwnd);

    // Every action is restricted to the explicitly selected executable and current Windows session.
    internal static string ActOnGame(string path, string action)
    {
        if (string.IsNullOrWhiteSpace(path)) return "Select a game executable first.";
        using var self = Process.GetCurrentProcess();
        int matched = 0, requested = 0, failed = 0;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
        {
            using (p)
            {
                try
                {
                    if (p.Id == self.Id || p.SessionId != self.SessionId ||
                        !Matches(p.MainModule?.FileName, path)) continue;
                    // Keep the process handle open; recheck window ownership before minimizing.
                    _ = p.Handle;
                    matched++;
                    bool ok;
                    switch (action)
                    {
                        case "Minimize":
                            var hwnd = p.MainWindowHandle;
                            GetWindowThreadProcessId(hwnd, out var owner);
                            ok = hwnd != IntPtr.Zero && owner == (uint)p.Id && ShowWindowAsync(hwnd, 6);
                            break;
                        case "Close": ok = p.CloseMainWindow(); break;
                        case "Force terminate": p.Kill(); ok = true; break;
                        default: ok = false; break;
                    }
                    if (ok) requested++; else failed++;
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException)
                { failed++; }
            }
        }
        return $"Matched {matched}; requests sent {requested}; failed/inaccessible {failed}. Requests are not proof of exit.";
    }
}
