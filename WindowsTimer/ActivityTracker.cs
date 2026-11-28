using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowsTimer;

internal sealed record Activity(string Category,string Name);
internal static class ActivityTracker
{
    internal static readonly GameRule VideoRule=new("YouTube","",null,null);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int max);
    internal static string Title(IntPtr hwnd)
    {
        var title=new StringBuilder(512);
        GetWindowText(hwnd,title,title.Capacity);
        return title.ToString();
    }
    internal static Activity? Classify(string path,string title,string? appId,GameRule? approved,IEnumerable<ActivityFolder> folders,bool youtube,bool minecraftJava=false)
    {
        string exe=Path.GetFileName(path);
        if(approved!=null)return new("Games",approved.Name);
        bool java=exe.Equals("java.exe",StringComparison.OrdinalIgnoreCase)||exe.Equals("javaw.exe",StringComparison.OrdinalIgnoreCase);
        if((java&&(minecraftJava||(title.StartsWith("Minecraft",StringComparison.OrdinalIgnoreCase)&&!title.StartsWith("Minecraft Launcher",StringComparison.OrdinalIgnoreCase))))
          || exe.Equals("Minecraft.Windows.exe",StringComparison.OrdinalIgnoreCase)
          || (appId??"").StartsWith("Microsoft.MinecraftUWP_",StringComparison.OrdinalIgnoreCase))
            return new("Games","Minecraft");
        if(exe.Equals("RobloxPlayerBeta.exe",StringComparison.OrdinalIgnoreCase)||exe.Equals("RobloxPlayer.exe",StringComparison.OrdinalIgnoreCase))return new("Games","Roblox");
        if(exe.Equals("BF2142.exe",StringComparison.OrdinalIgnoreCase)||exe.Equals("bf2142-recomp.exe",StringComparison.OrdinalIgnoreCase))return new("Games","Battlefield 2142");
        if(youtube&&new[]{"chrome.exe","msedge.exe","firefox.exe","brave.exe","opera.exe","vivaldi.exe"}.Contains(exe,StringComparer.OrdinalIgnoreCase)
            &&(title.Contains(" - YouTube",StringComparison.OrdinalIgnoreCase)||title.Contains(" — YouTube",StringComparison.OrdinalIgnoreCase)||title.StartsWith("YouTube",StringComparison.OrdinalIgnoreCase)))
            return new("Video","YouTube");
        foreach(var folder in folders)
        {
            try
            {
                if(string.IsNullOrWhiteSpace(path))continue;
                string prefix=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder.Path))+Path.DirectorySeparatorChar;
                if(Path.GetFullPath(path).StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return new("Games",folder.Name);
            }
            catch(Exception e) when(e is ArgumentException or IOException or NotSupportedException){}
        }
        return null;
    }
}
