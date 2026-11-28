using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WindowsTimer;

internal static class GameDiscovery
{
    [DllImport("shell32.dll", SetLastError=true)] private static extern IntPtr CommandLineToArgvW([MarshalAs(UnmanagedType.LPWStr)] string command, out int argc);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr p);

    internal static bool IsJava(string path) => new[] { "java.exe", "javaw.exe" }.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
    internal static string[] Arguments(int pid)
    {
        // WMI via built-in COM, no dependency or subprocess. Never persist full command lines.
        object? locator = null, service = null, results = null;
        try
        {
            locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!);
            service = ((dynamic)locator!).ConnectServer(".", @"root\cimv2");
            results = ((dynamic)service!).ExecQuery($"SELECT CommandLine FROM Win32_Process WHERE ProcessId={pid}");
            foreach (var item in (dynamic)results!)
            {
                try
                {
                    string? command = item.CommandLine as string;
                    if (string.IsNullOrEmpty(command)) return Array.Empty<string>();
                    var ptr = CommandLineToArgvW(command, out int n);
                    if (ptr == IntPtr.Zero) return Array.Empty<string>();
                    try { return Enumerable.Range(0,n).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(ptr,i*IntPtr.Size)) ?? "").Skip(1).ToArray(); }
                    finally { LocalFree(ptr); }
                }
                finally { Release(item); }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or ArgumentException) { }
        finally { Release(results); Release(service); Release(locator); }
        return Array.Empty<string>();
    }
    private static void Release(object? obj) { if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj); }
    internal static bool Matches(GameRule rule, Process p)
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            if (p.Id == self.Id || p.SessionId != self.SessionId) return false;
            var path = p.MainModule?.FileName;
            if (path == null) return false;
            if (rule.JavaArgument == null) return !IsJava(path) && Native.Matches(path,rule.Path);
            return IsJava(path) && Arguments(p.Id).Contains(rule.JavaArgument, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException) { return false; }
    }
    internal static List<GameRule> Running()
    {
        var list = new List<GameRule>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || p.Id == Environment.ProcessId) continue;
                    var path = p.MainModule?.FileName;
                    if (path != null) list.Add(new GameRule(string.IsNullOrWhiteSpace(p.MainWindowTitle) ? p.ProcessName : p.MainWindowTitle, path));
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        return list.DistinctBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).OrderBy(x=>x.Name).ToList();
    }
    internal static List<GameRule> Installed()
    {
        var list = new List<GameRule>();
        object? shell = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            foreach (var folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder,"*.lnk",new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true}))
                {
                    object? shortcut = null;
                    try
                    {
                        shortcut = ((dynamic)shell!).CreateShortcut(file);
                        string path = ((dynamic)shortcut).TargetPath;
                        if (File.Exists(path) && path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) list.Add(new(Path.GetFileNameWithoutExtension(file),path));
                    }
                    catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) {}
                    finally { Release(shortcut); }
                }
            }
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) {}
        finally { Release(shell); }
        // Uninstall registry locations: bounded executable scan, candidates only.
        foreach (var root in new[]{Registry.CurrentUser,Registry.LocalMachine})
        foreach (var key in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"})
        {
            try
            {
                using var k = root.OpenSubKey(key);
                if (k == null) continue;
                foreach (var name in k.GetSubKeyNames())
                {
                    using var entry = k.OpenSubKey(name);
                    var dir = entry?.GetValue("InstallLocation") as string;
                    if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
                    var display = entry?.GetValue("DisplayName") as string ?? name;
                    try { foreach (var exe in Directory.EnumerateFiles(dir,"*.exe").Take(20)) list.Add(new(display+" — "+Path.GetFileName(exe),exe)); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {}
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) {}
        }
        return list.DistinctBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).OrderBy(x=>x.Name).ToList();
    }
    internal static string Act(GameRule rule, string action)
    {
        int ok=0, failed=0;
        foreach (var p in Process.GetProcesses())
        {
            using(p)
            {
                try
                {
                    if (!Matches(rule,p)) continue;
                    _ = p.Handle;
                    bool sent = false;
                    if (action=="Close") sent=p.CloseMainWindow();
                    if (action=="Minimize")
                    {
                        var hwnd=p.MainWindowHandle;
                        Native.GetWindowThreadProcessId(hwnd,out uint owner);
                        sent=hwnd!=IntPtr.Zero && owner==(uint)p.Id && Native.ShowWindowAsync(hwnd,6);
                    }
                    if (action=="Force terminate") { p.Kill(); sent=true; }
                    if(sent) ok++; else failed++;
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { failed++; }
            }
        }
        return $"Action requested: {ok}; failed: {failed}.";
    }
}
