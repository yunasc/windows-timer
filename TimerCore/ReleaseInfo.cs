using System.Text.Json;
namespace WindowsTimer.Core;
public sealed record ReleaseInfo(Version Version,string Hash,long Size)
{
    public static ReleaseInfo? Parse(string json,Version current,string assetName="WindowsTimer.exe")
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        var tag=root.GetProperty("tag_name").GetString();
        if(tag==null||!tag.StartsWith("v")||!System.Version.TryParse(tag[1..],out var latest)||latest.Build<0||latest.Revision>=0)
            throw new InvalidDataException("Invalid release version.");
        var version=new Version(latest.Major,latest.Minor,latest.Build,0);
        var installed=new Version(current.Major,current.Minor,Math.Max(0,current.Build),Math.Max(0,current.Revision));
        if(version<=installed)return null;
        var asset=root.GetProperty("assets").EnumerateArray().FirstOrDefault(x=>x.GetProperty("name").GetString()==assetName);
        if(asset.ValueKind==JsonValueKind.Undefined)throw new InvalidDataException("Release executable missing.");
        var digest=asset.GetProperty("digest").GetString()??"";
        if(!digest.StartsWith("sha256:")||digest.Length!=71||!digest[7..].All(Uri.IsHexDigit))throw new InvalidDataException("Release SHA-256 missing.");
        var size=asset.GetProperty("size").GetInt64();
        if(size<=0||size>300_000_000)throw new InvalidDataException("Unexpected release size.");
        return new(version,digest[7..],size);
    }
}
