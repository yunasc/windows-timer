using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowsTimer;

internal static class Native
{
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] internal static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW")] internal static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
    [DllImport("kernel32.dll")] private static extern bool QueryUnbiasedInterruptTime(out ulong ticks);

    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd,System.Text.StringBuilder text,int max);
    internal static string Title(IntPtr hwnd)
    {
        var title=new System.Text.StringBuilder(512);
        GetWindowText(hwnd,title,title.Capacity);
        return title.ToString();
    }
    internal static TimeSpan Now()
    {
        if (!QueryUnbiasedInterruptTime(out var ticks))
            throw new InvalidOperationException("Windows monotonic clock unavailable.");
        return TimeSpan.FromTicks((long)ticks);
    }

    [DllImport("kernel32.dll",SetLastError=true)] private static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool QueryFullProcessImageName(IntPtr process,uint flags,System.Text.StringBuilder path,ref uint size);
    [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GetProcessTimes(IntPtr process,out long created,out long exited,out long kernel,out long user);
    [DllImport("kernel32.dll",SetLastError=true)] private static extern bool TerminateProcess(IntPtr process,uint exitCode);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool PostMessage(IntPtr hwnd,uint msg,IntPtr wparam,IntPtr lparam);

    internal static (string Path,long Created)? Identity(int pid)
    {
        var handle=OpenProcess(0x1000,false,(uint)pid);
        if(handle==IntPtr.Zero)return null;
        try
        {
            var path=new System.Text.StringBuilder(32768);uint size=(uint)path.Capacity;
            if(!QueryFullProcessImageName(handle,0,path,ref size)||!GetProcessTimes(handle,out long created,out _,out _,out _))return null;
            return (path.ToString(),created);
        }
        finally{CloseHandle(handle);}
    }
    internal static bool Terminate(int pid,long expectedCreated)
    {
        var handle=OpenProcess(0x1001,false,(uint)pid);
        if(handle==IntPtr.Zero)return false;
        try{return GetProcessTimes(handle,out long created,out _,out _,out _)&&created==expectedCreated&&TerminateProcess(handle,1);}
        finally{CloseHandle(handle);}
    }
    internal static bool Matches(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    internal static Screen ScreenFor(IntPtr hwnd) =>
        hwnd == IntPtr.Zero ? Screen.PrimaryScreen! : Screen.FromHandle(hwnd);

}
