using System;
using System.Linq;

namespace WindowsTimer;

// Recognizes a Minecraft: Java Edition client from its java/javaw command line,
// whichever launcher started it (official, TLauncher, Prism, CurseForge and others).
// Launchers differ, but the game itself always starts through one of these entry points.
internal static class MinecraftJava
{
    // Stored as GameRule.JavaArgument: "any Minecraft Java client", not one exact token.
    internal const string AnyClient = "minecraft-java:any-client";
    internal const string DisplayName = "Minecraft: Java Edition";
    internal static readonly string[] EntryPoints =
    {
        "net.minecraft.client.main.Main",                    // vanilla
        "net.fabricmc.loader.impl.launch.knot.KnotClient",   // Fabric
        "net.fabricmc.loader.launch.knot.KnotClient",        // older Fabric
        "org.quiltmc.loader.impl.launch.knot.KnotClient",    // Quilt
        "cpw.mods.bootstraplauncher.BootstrapLauncher",      // Forge 1.17-1.20.2, NeoForge
        "cpw.mods.modlauncher.Launcher",                     // Forge 1.13-1.16
        "net.minecraftforge.bootstrap.ForgeBootstrap",       // Forge 1.20.3+
        "net.neoforged.fml.startup.Client",                  // newer NeoForge
        "net.minecraft.launchwrapper.Launch",                // OptiFine and Forge up to 1.12
    };
    internal static bool IsEntryPoint(string? token) => token != null && EntryPoints.Contains(token, StringComparer.Ordinal);
    internal static bool IsClient(string[]? args)
    {
        if (args == null || !args.Any(IsEntryPoint)) return false;
        // Mod loaders also start dedicated servers; a server is not someone playing.
        if (args.Any(x => x.Equals("nogui", StringComparison.OrdinalIgnoreCase) || x.Equals("--nogui", StringComparison.OrdinalIgnoreCase))) return false;
        int target = Array.FindIndex(args, x => x.Equals("--launchTarget", StringComparison.Ordinal));
        return !(target >= 0 && target + 1 < args.Length && args[target + 1].Contains("server", StringComparison.OrdinalIgnoreCase));
    }
    // Older rules stored one exact entry point; they now cover every Minecraft Java client.
    internal static bool CoversAnyClient(string? marker) => marker == AnyClient || IsEntryPoint(marker);
}
