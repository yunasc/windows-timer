using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WindowsTimer;

internal static class GameDiscovery
{
    [DllImport("shell32.dll", SetLastError=true)] private static extern IntPtr CommandLineToArgvW([MarshalAs(UnmanagedType.LPWStr)] string command, out int argc);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr p);

    [DllImport("kernel32.dll",SetLastError=true)] private static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern int GetApplicationUserModelId(IntPtr process,ref uint length,System.Text.StringBuilder? id);
    internal static string? AppId(int pid)
    {
        var handle=OpenProcess(0x1000,false,(uint)pid);
        if(handle==IntPtr.Zero)return null;
        try
        {
            uint len=0;
            if(GetApplicationUserModelId(handle,ref len,null)!=122||len==0||len>4096)return null;
            var id=new System.Text.StringBuilder((int)len);
            return GetApplicationUserModelId(handle,ref len,id)==0?id.ToString():null;
        }
        finally{CloseHandle(handle);}
    }
    internal static string DisplayName(string path,string title)
    {
        if(title.Contains("Minecraft",StringComparison.OrdinalIgnoreCase))return "Minecraft";
        if(title.Contains("Roblox",StringComparison.OrdinalIgnoreCase))return "Roblox";
        if(!string.IsNullOrWhiteSpace(title))return title;
        try
        {
            var v=FileVersionInfo.GetVersionInfo(path);
            return new[]{v.ProductName,v.FileDescription,Path.GetFileNameWithoutExtension(path)}.FirstOrDefault(x=>!string.IsNullOrWhiteSpace(x))??path;
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or System.ComponentModel.Win32Exception){return Path.GetFileNameWithoutExtension(path);}
    }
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
    // Process creation time prevents a recycled PID inheriting another Java command line.
    private sealed record JavaLookup(Task<string[]> Work,DateTimeOffset Started);
    private static readonly ConcurrentDictionary<(int Pid,long Created),JavaLookup> JavaCache=new();
    internal static string[]? CachedArguments(int pid,long created)
    {
        var key=(pid,created);var now=DateTimeOffset.UtcNow;
        foreach(var entry in JavaCache)
            if(entry.Value.Work.IsCompleted&&(now-entry.Value.Started>TimeSpan.FromMinutes(10)||entry.Key.Pid==pid&&entry.Key.Created!=created))
                JavaCache.TryRemove(entry.Key,out _);
        if(!JavaCache.TryGetValue(key,out var lookup))
        {
            // Bound queued/in-flight work; no WMI call on the dispatcher.
            if(JavaCache.Count>=128)return null;
            lookup=JavaCache.GetOrAdd(key,_=>new(Task.Run(()=>{
                var args=Arguments(pid);
                return Native.Identity(pid)?.Created==created?args:Array.Empty<string>();
            }),now));
        }
        if(!lookup.Work.IsCompleted)return null;
        if(!lookup.Work.IsCompletedSuccessfully||lookup.Work.Result.Length==0)
        {
            if(now-lookup.Started>TimeSpan.FromSeconds(10))JavaCache.TryRemove(key,out _);
            return null;
        }
        return lookup.Work.Result;
    }
    private static void Release(object? obj) { if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj); }
    private static readonly int CurrentSession=Process.GetCurrentProcess().SessionId;
    internal static bool Matches(GameRule rule,Process p)
    {
        try
        {
            if(p.Id==Environment.ProcessId||p.SessionId!=CurrentSession)return false;
            var identity=Native.Identity(p.Id);
            return identity!=null&&MatchesIdentity(rule,identity.Value.Path,AppId(p.Id),IsJava(identity.Value.Path)?CachedArguments(p.Id,identity.Value.Created):null);
        }
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException){return false;}
    }
    internal static bool MatchesIdentity(GameRule rule,string path,string? appId,string[]? args)
    {
        if(!string.IsNullOrEmpty(rule.AppId))return string.Equals(appId,rule.AppId,StringComparison.OrdinalIgnoreCase);
        if(rule.JavaArgument==null)return !IsJava(path)&&Native.Matches(path,rule.Path);
        if(!IsJava(path)||args==null)return false;
        return MinecraftJava.CoversAnyClient(rule.JavaArgument)?MinecraftJava.IsClient(args):args.Contains(rule.JavaArgument,StringComparer.Ordinal);
    }
    internal static readonly GameRule MinecraftRule=new(MinecraftJava.DisplayName,"",MinecraftJava.AnyClient);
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
                    var path = Native.Identity(p.Id)?.Path;
                    if (path != null)
                    {
                        string title=DisplayName(path,p.MainWindowTitle);
                        string? marker=null;
                        if(IsJava(path))
                        {
                            var args=Arguments(p.Id);
                            // One entry for Minecraft Java, whichever launcher or Java runtime started it.
                            if(MinecraftJava.IsClient(args)){list.Add(MinecraftRule);continue;}
                            int jar=Array.IndexOf(args,"-jar");
                            if(marker==null&&jar>=0&&jar+1<args.Length&&args[jar+1].EndsWith(".jar",StringComparison.OrdinalIgnoreCase))marker=args[jar+1];
                        }
                        list.Add(new GameRule(title,path,marker,AppId(p.Id)));
                    }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        return list.DistinctBy(x=>(x.Path.ToUpperInvariant(),x.JavaArgument,x.AppId)).OrderBy(x=>x.Name).ToList();
    }
    // Everything the "Find games" list offers, grouped: what is open now first, then games, then other programs.
    internal static GameCandidate[] Candidates()
    {
        var found=new List<GameCandidate>();
        foreach(var r in Running())
            found.Add(new(r,GamePicker.OpenNow,r==MinecraftRule?"Minecraft is running now":r.AppId!=null?"Windows app":Path.GetFileName(r.Path)));
        found.Add(new(MinecraftRule,GamePicker.Games,"Works with TLauncher, the official launcher and any other, with or without mods"));
        found.AddRange(Installed());
        return GamePicker.Arrange(found);
    }
    private static string Group(string name)=>GamePicker.LooksLikeGame(name)?GamePicker.Games:GamePicker.Other;
    internal static List<GameCandidate> Installed()
    {
        var list = new List<GameCandidate>();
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
                        if (File.Exists(path) && path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && !GamePicker.IsNoise(path))
                        {
                            var name=Path.GetFileNameWithoutExtension(file);
                            list.Add(new(new(name,path),Group(name),"Start menu · "+Path.GetFileName(path)));
                        }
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
                    try { foreach (var exe in Directory.EnumerateFiles(dir,"*.exe").Where(x=>!GamePicker.IsNoise(x)).Take(20)) list.Add(new(new(display,exe),Group(display),"Installed · "+Path.GetFileName(exe))); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {}
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) {}
        }
        AddSteamCandidates(list);
        AddShellApps(list);
        return list;
    }
    private static void AddShellApps(List<GameCandidate> list)
    {
        object? shell=null,folder=null,items=null;
        try
        {
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            folder=((dynamic)shell!).NameSpace("shell:AppsFolder");
            if(folder==null)return;
            items=((dynamic)folder).Items();
            foreach(var item in (dynamic)items!)
            {
                try
                {
                    string? id=item.ExtendedProperty("System.AppUserModel.ID") as string;
                    string? name=item.Name as string;
                    if(!string.IsNullOrWhiteSpace(id)&&id.Contains('!')&&!string.IsNullOrWhiteSpace(name))list.Add(new(new(name,"",null,id),Group(name),"Windows app"));
                }
                finally{Release(item);}
            }
        }
        catch(Exception ex) when(ex is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}
        finally{Release(items);Release(folder);Release(shell);}
    }
    internal static List<ActivityFolder> SteamActivityFolders()
    {
        var folders=new List<ActivityFolder>();
        VisitSteamInstalls((name,root)=>folders.Add(new(name,root)));
        return folders;
    }
    private static void AddSteamCandidates(List<GameCandidate> list)
    {
        VisitSteamInstalls((name,root)=>{
            foreach(var exe in Directory.EnumerateFiles(root,"*.exe",new EnumerationOptions{RecurseSubdirectories=true,MaxRecursionDepth=3,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint}).Where(x=>!GamePicker.IsNoise(x)).Take(100))
                list.Add(new(new(name,exe),GamePicker.Games,"Steam · "+Path.GetRelativePath(root,exe)));
        });
    }
    private static void VisitSteamInstalls(Action<string,string> visit)
    {
        try
        {
            using var key=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var steam=key?.GetValue("SteamPath") as string;
            if(string.IsNullOrWhiteSpace(steam))return;
            var libs=new HashSet<string>(StringComparer.OrdinalIgnoreCase){steam};
            var libraryFile=Path.Combine(steam,"steamapps","libraryfolders.vdf");
            if(File.Exists(libraryFile))
                foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(libraryFile),@"""path""\s+""([^""]+)"""))
                    libs.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
            foreach(var lib in libs)
            {
                var apps=Path.Combine(lib,"steamapps");
                if(!Directory.Exists(apps))continue;
                foreach(var manifest in Directory.EnumerateFiles(apps,"appmanifest_*.acf"))
                {
                    var text=File.ReadAllText(manifest);
                    var name=System.Text.RegularExpressions.Regex.Match(text,@"""name""\s+""([^""]+)""").Groups[1].Value;
                    var dir=System.Text.RegularExpressions.Regex.Match(text,@"""installdir""\s+""([^""]+)""").Groups[1].Value;
                    if(string.IsNullOrWhiteSpace(dir)||dir!=Path.GetFileName(dir))continue;
                    var root=Path.Combine(apps,"common",dir);
                    if(!Directory.Exists(root))continue;
                    visit(name==""?dir:name,root);
                }
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException){}
    }
    // Automatic policy requests are scoped to the sampled foreground window.
    internal static string ActForeground(GameRule rule,string action,IntPtr hwnd)
    {
        if(hwnd==IntPtr.Zero||Native.GetForegroundWindow()!=hwnd)return "Action failed: foreground changed.";
        Native.GetWindowThreadProcessId(hwnd,out uint pid);
        if(pid==0)return "No foreground process.";
        try{using var p=Process.GetProcessById((int)pid);return ActOne(rule,action,p,hwnd)?"Action requested.":"Action failed or identity unavailable.";}
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException){return "Action failed: "+ex.Message;}
    }
    // Explicit parent action: restrict candidates by executable name; packaged rules without a path
    // are handled separately on the explicit parent action worker.
    internal static string Act(GameRule rule,string action)
    {
        int ok=0,failed=0;
        // A catalog-only packaged rule has no executable name. An explicit parent request
        // may scan once on a worker; automatic enforcement never takes this path.
        if(!string.IsNullOrEmpty(rule.AppId)&&string.IsNullOrWhiteSpace(rule.Path))
        {
            foreach(var p in Process.GetProcesses())
            using(p)
            {
                try
                {
                    if(p.Id==Environment.ProcessId||p.SessionId!=CurrentSession||!string.Equals(AppId(p.Id),rule.AppId,StringComparison.OrdinalIgnoreCase))continue;
                    if(ActOne(rule,action,p,p.MainWindowHandle,true))ok++;else failed++;
                }
                catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException){failed++;}
            }
            return $"Action requested: {ok}; failed: {failed}.";
        }
        var names=rule.JavaArgument!=null?new[]{"java","javaw"}:new[]{Path.GetFileNameWithoutExtension(rule.Path)};
        foreach(var name in names)
        {
            if(string.IsNullOrWhiteSpace(name))continue;
            foreach(var p in Process.GetProcessesByName(name))
            using(p)
            {
                try{if(ActOne(rule,action,p,p.MainWindowHandle,true))ok++;else failed++;}
                catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException){failed++;}
            }
        }
        return $"Action requested: {ok}; failed or unmatched: {failed}.";
    }
    private static bool ActOne(GameRule rule,string action,Process p,IntPtr hwnd,bool manual=false)
    {
        if(p.Id==Environment.ProcessId||p.SessionId!=CurrentSession)return false;
        var identity=Native.Identity(p.Id);
        if(identity==null)return false;
        string[]? args=null;
        if(IsJava(identity.Value.Path)&&rule.JavaArgument!=null)args=manual?Arguments(p.Id):CachedArguments(p.Id,identity.Value.Created);
        if(!MatchesIdentity(rule,identity.Value.Path,AppId(p.Id),args))return false;
        if(Native.Identity(p.Id)?.Created!=identity.Value.Created)return false;
        if(action=="Force terminate")return Native.Terminate(p.Id,identity.Value.Created);
        Native.GetWindowThreadProcessId(hwnd,out uint owner);
        if(hwnd==IntPtr.Zero||owner!=(uint)p.Id)return false;
        return action switch {"Close"=>Native.PostMessage(hwnd,0x0010,IntPtr.Zero,IntPtr.Zero),"Minimize"=>Native.ShowWindowAsync(hwnd,6),_=>false};
    }
}
