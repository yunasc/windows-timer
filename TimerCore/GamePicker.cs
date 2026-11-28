using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WindowsTimer;

// One row of the "Find games" list: what gets approved, which group it shows under, and a short hint.
internal sealed record GameCandidate(GameRule Rule,string Group,string Detail);
internal static class GamePicker
{
    internal const string OpenNow="Open right now",Games="Games",Other="Other programs";
    private static readonly string[] Order={OpenNow,Games,Other};
    // Installers, updaters, crash reporters and helper processes are never what a parent wants to approve.
    private static readonly Regex Noise=new(@"^(unins\d*|uninstall.*|.*setup.*|.*install(er)?|.*updat(e|er|ing)|.*crash.*|.*report(er)?|.*helper.*|.*redist.*|vc_?redist.*|dotnet.*|.*subprocess.*|qtwebengineprocess|.*elevat.*|.*service|.*server|.*diagnostic.*|.*benchmark.*|.*_debug)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static bool IsNoise(string path)
    {
        if(string.IsNullOrWhiteSpace(path))return false;
        return Noise.IsMatch(Path.GetFileNameWithoutExtension(path));
    }
    private static readonly string[] KnownGames={"Minecraft","Roblox","Fortnite","Battlefield","Steam","Epic Games","Xbox","Among Us","Genshin","Valorant","League of Legends","Counter-Strike","Terraria","Stardew","Rocket League","Brawlhalla","Geometry Dash"};
    internal static bool LooksLikeGame(string name)=>KnownGames.Any(k=>name.Contains(k,StringComparison.OrdinalIgnoreCase));
    // Earlier groups win when the same game is found twice; groups keep a fixed order, names sort inside them.
    internal static GameCandidate[] Arrange(IEnumerable<GameCandidate> found)=>found
        .DistinctBy(x=>(x.Rule.Path.ToUpperInvariant(),x.Rule.JavaArgument,x.Rule.AppId))
        .OrderBy(x=>Array.IndexOf(Order,x.Group)).ThenBy(x=>x.Rule.JavaArgument==MinecraftJava.AnyClient?0:1).ThenBy(x=>x.Rule.Name,StringComparer.CurrentCultureIgnoreCase)
        .ToArray();
    internal static GameCandidate[] Search(GameCandidate[] all,string query)
    {
        query=query.Trim();
        if(query.Length==0)return all;
        return all.Where(x=>x.Rule.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||x.Detail.Contains(query,StringComparison.OrdinalIgnoreCase)||(x.Rule.AppId??x.Rule.Path).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}
