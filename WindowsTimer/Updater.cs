using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace WindowsTimer;

internal static class Updater
{
    private const string PrivateApi="https://api.github.com/repos/yunasc/windows-timer";
    private const string PublicApi="https://api.github.com/repos/yunasc/windows-timer-releases";
    private const string Credential="WindowsTimer.GitHubReleaseRead";
    private static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowsTimer","updates");
    internal static Version CurrentVersion=>typeof(Updater).Assembly.GetName().Version??new Version(0,0,0,0);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct Cred
    {
        public uint Flags,Type;
        public string? TargetName,Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist,AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias,UserName;
    }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool CredWrite(ref Cred c,uint flags);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool CredRead(string target,uint type,uint flags,out IntPtr c);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool CredDelete(string target,uint type,uint flags);
    [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr p);
    internal static void SaveToken(string token)
    {
        if(string.IsNullOrWhiteSpace(token)){CredDelete(Credential,1,0);return;}
        var bytes=Encoding.Unicode.GetBytes(token.Trim());var ptr=Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes,0,ptr,bytes.Length);
            var c=new Cred{Type=1,TargetName=Credential,CredentialBlob=ptr,CredentialBlobSize=(uint)bytes.Length,Persist=2,UserName="GitHub"};
            if(!CredWrite(ref c,0))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally{for(int i=0;i<bytes.Length;i++)Marshal.WriteByte(ptr,i,0);Array.Clear(bytes);Marshal.FreeHGlobal(ptr);}
    }
    private static string? Token()
    {
        if(!CredRead(Credential,1,0,out var ptr))return null;
        try{var c=Marshal.PtrToStructure<Cred>(ptr);return Marshal.PtrToStringUni(c.CredentialBlob,(int)c.CredentialBlobSize/2);}
        finally{CredFree(ptr);}
    }
    internal static async Task<(string Path,string Hash)?> DownloadAsync()
    {
        if(!string.IsNullOrEmpty(typeof(Updater).Assembly.Location))throw new InvalidOperationException("Updates require the published single-file WindowsTimer.exe.");
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=true}){Timeout=TimeSpan.FromMinutes(5)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WindowsTimer/"+CurrentVersion);
        string api=PublicApi;
        using var publicMeta=await http.GetAsync(PublicApi+"/releases/latest");
        var token=publicMeta.StatusCode==System.Net.HttpStatusCode.NotFound?Token():null;
        if(!string.IsNullOrEmpty(token)){api=PrivateApi;http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",token);}
        using var privateMeta=api==PrivateApi?await http.GetAsync(PrivateApi+"/releases/latest"):null;
        var meta=privateMeta??publicMeta;
        if(meta.StatusCode==System.Net.HttpStatusCode.NotFound)throw new InvalidOperationException("Public update channel is not published yet.");
        meta.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await meta.Content.ReadAsStringAsync());
        var root=doc.RootElement;
        if(!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v'),out var latest))return null;
        var version=new Version(latest.Major,latest.Minor,Math.Max(0,latest.Build),0);
        if(version<=CurrentVersion)return null;
        var asset=root.GetProperty("assets").EnumerateArray().FirstOrDefault(x=>x.GetProperty("name").GetString()=="WindowsTimer.exe");
        if(asset.ValueKind==JsonValueKind.Undefined)throw new InvalidDataException("Release executable missing.");
        var digest=asset.GetProperty("digest").GetString()??"";
        if(!digest.StartsWith("sha256:")||digest.Length!=71||!digest[7..].All(Uri.IsHexDigit))throw new InvalidDataException("Release SHA-256 missing.");
        var size=asset.GetProperty("size").GetInt64();if(size<=0||size>300_000_000)throw new InvalidDataException("Unexpected release size.");
        Directory.CreateDirectory(Root);
        var staged=Path.Combine(Root,"WindowsTimer-"+version.ToString(3)+".exe");
        var temp=staged+".part";
        using(var req=new HttpRequestMessage(HttpMethod.Get,api==PublicApi?"https://github.com/yunasc/windows-timer-releases/releases/download/v"+version.ToString(3)+"/WindowsTimer.exe":PrivateApi+"/releases/assets/"+asset.GetProperty("id").GetInt64()))
        {
            req.Headers.Accept.ParseAdd("application/octet-stream");
            using var response=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead);response.EnsureSuccessStatusCode();
            await using var src=await response.Content.ReadAsStreamAsync();
            await using var dst=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None);
            var buffer=new byte[65536];long count=0;int n;
            while((n=await src.ReadAsync(buffer))>0){count+=n;if(count>size)throw new InvalidDataException("Release size exceeded.");await dst.WriteAsync(buffer.AsMemory(0,n));}
            if(count!=size)throw new InvalidDataException("Incomplete download.");
        }
        if(!Verify(temp,digest[7..])){File.Delete(temp);throw new InvalidDataException("Release checksum mismatch.");}
        File.Move(temp,staged,true);
        return (staged,digest[7..]);
    }
    private static bool Verify(string path,string hash)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(hash,StringComparison.OrdinalIgnoreCase);
    }
    internal static void Apply(string staged,string hash)
    {
        var current=Environment.ProcessPath??throw new InvalidOperationException("Executable path unavailable.");
        if(!Path.GetFileName(current).Equals("WindowsTimer.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Use the original WindowsTimer.exe filename.");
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
               !Path.GetFileName(target).Equals("WindowsTimer.exe",StringComparison.OrdinalIgnoreCase)||
               !Verify(stage,hash))throw new InvalidDataException("Invalid update location or digest.");
            try{using var old=Process.GetProcessById(pid);if(!old.WaitForExit(30000))throw new TimeoutException("App did not exit.");}
            catch(ArgumentException){}
            var next=target+".new";backup=target+".backup";
            File.Copy(stage,next,true);
            if(!Verify(next,hash))throw new InvalidDataException("Staged copy mismatch.");
            File.Replace(next,target,backup,true);replaced=true;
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
