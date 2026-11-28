using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace WindowsTimer;

internal static class Updater
{
    private const string Api="https://api.github.com/repos/yunasc/windows-timer";
    private static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowsTimer","updates");
    internal static void Cleanup(string? directory=null)
    {
        var dir=directory??Root;
        if(!Directory.Exists(dir))return;
        try
        {
            foreach(var pattern in new[]{"update-helper-*.exe","WindowsTimer-*.exe","WindowsTimer-*.exe.part"})
            foreach(var file in Directory.EnumerateFiles(dir,pattern))
                try{File.Delete(file);}catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
    }
    // Do not silently switch a standalone installation to a runtime-dependent executable.
#if LITE_BUILD
    internal const string ReleaseAsset="WindowsTimer-lite.exe";
#else
    internal const string ReleaseAsset="WindowsTimer.exe";
#endif
    private static bool IsInstallName(string path)=>Path.GetFileName(path).Equals("WindowsTimer.exe",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(path).Equals("WindowsTimer-lite.exe",StringComparison.OrdinalIgnoreCase);
    internal static Version CurrentVersion=>typeof(Updater).Assembly.GetName().Version??new Version(0,0,0,0);
    // An empty Assembly.Location is exactly how a single-file app is told apart from a dotnet-run build;
    // IL3000 warns about that very behaviour, so the check is kept and the warning is suppressed here only.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("SingleFile","IL3000:Avoid accessing Assembly file path when publishing as a single file",Justification="An empty location is the single-file signal this check relies on.")]
    private static bool IsSingleFile()=>string.IsNullOrEmpty(typeof(Updater).Assembly.Location);
    internal static async Task<(string Path,string Hash)?> DownloadAsync()
    {
        if(!IsSingleFile())throw new InvalidOperationException("Updates require the published single-file WindowsTimer.exe.");
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=true}){Timeout=TimeSpan.FromMinutes(5)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WindowsTimer/"+CurrentVersion);
        using var meta=await http.GetAsync(Api+"/releases/latest");
        if(meta.StatusCode==System.Net.HttpStatusCode.NotFound)throw new InvalidOperationException("No public release available yet.");
        meta.EnsureSuccessStatusCode();
        var release=WindowsTimer.Core.ReleaseInfo.Parse(await meta.Content.ReadAsStringAsync(),CurrentVersion,ReleaseAsset);
        if(release==null)return null;
        var version=release.Version;var digest=release.Hash;var size=release.Size;
        Directory.CreateDirectory(Root);
        var staged=Path.Combine(Root,"WindowsTimer-"+version.ToString(3)+".exe");
        var temp=staged+".part";
        using(var req=new HttpRequestMessage(HttpMethod.Get,"https://github.com/yunasc/windows-timer/releases/download/v"+version.ToString(3)+"/"+ReleaseAsset))
        {
            using var response=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead);response.EnsureSuccessStatusCode();
            await using var src=await response.Content.ReadAsStreamAsync();
            await using var dst=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None);
            var buffer=new byte[65536];long count=0;int n;
            while((n=await src.ReadAsync(buffer))>0){count+=n;if(count>size)throw new InvalidDataException("Release size exceeded.");await dst.WriteAsync(buffer.AsMemory(0,n));}
            if(count!=size)throw new InvalidDataException("Incomplete download.");
        }
        if(!Verify(temp,digest)){File.Delete(temp);throw new InvalidDataException("Release checksum mismatch.");}
        File.Move(temp,staged,true);
        return (staged,digest);
    }
    internal static bool Verify(string path,string hash)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(hash,StringComparison.OrdinalIgnoreCase);
    }
    internal static void ReplaceVerified(string target,string stage,string hash)
    {
        if(!Verify(stage,hash))throw new InvalidDataException("Staged checksum mismatch.");
        var next=target+".new";
        File.Copy(stage,next,true);
        if(!Verify(next,hash))throw new InvalidDataException("Staged copy mismatch.");
        File.Replace(next,target,target+".backup",true);
    }
    internal static void Apply(string staged,string hash)
    {
        var current=Environment.ProcessPath??throw new InvalidOperationException("Executable path unavailable.");
        if(!IsInstallName(current))throw new InvalidOperationException("Use the original WindowsTimer.exe or WindowsTimer-lite.exe filename.");
        var helper=Path.Combine(Root,"update-helper-"+Guid.NewGuid().ToString("N")+".exe");
        File.Copy(current,helper);
        var start=new ProcessStartInfo(helper){UseShellExecute=false,CreateNoWindow=true};
        foreach(var arg in new[]{"--apply-update",Environment.ProcessId.ToString(),current,staged,hash})start.ArgumentList.Add(arg);
        _=Process.Start(start)??throw new InvalidOperationException("Update helper could not start.");
    }
    internal static bool TryApply(string[] args)
    {
        if(args.Length==0||args[0]!="--apply-update")return false;
        string? backup=null,target=null;bool replaced=false;
        try
        {
            if(args.Length!=5||!int.TryParse(args[1],out var pid))throw new InvalidDataException("Invalid update arguments.");
            target=Path.GetFullPath(args[2]);var stage=Path.GetFullPath(args[3]);var hash=args[4];
            var self=Environment.ProcessPath??"";
            if(!Path.GetDirectoryName(self)!.Equals(Root,StringComparison.OrdinalIgnoreCase)||
               !Path.GetFileName(self).StartsWith("update-helper-",StringComparison.Ordinal)||
               !Path.GetDirectoryName(stage)!.Equals(Root,StringComparison.OrdinalIgnoreCase)||
               !IsInstallName(target)||
               !Verify(stage,hash))throw new InvalidDataException("Invalid update location or digest.");
            try{using var old=Process.GetProcessById(pid);if(!old.WaitForExit(30000))throw new TimeoutException("App did not exit.");}
            catch(ArgumentException){}
            backup=target+".backup";
            ReplaceVerified(target,stage,hash);replaced=true;
            _=Process.Start(new ProcessStartInfo(target){UseShellExecute=false})??throw new InvalidOperationException("Unable to restart.");
            // Keep previous binary for manual rollback; user settings live separately.
        }
        catch(Exception ex)
        {
            try{if(replaced&&target!=null&&backup!=null&&File.Exists(backup)){File.Copy(backup,target,true);Process.Start(new ProcessStartInfo(target){UseShellExecute=false});}}catch{}
            System.Windows.MessageBox.Show("Windows Timer update failed: "+ex.Message);
        }
        return true;
    }
}
