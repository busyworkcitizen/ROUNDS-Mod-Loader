using Mono.Cecil;
using RoundsModLoader.Core;

namespace RoundsModLoader;

/// <summary>What --smoke-test checks after the window opens: that the finished app can do its file work.
/// The packed app (one file, or a Mac app) loads its parts differently from the unpacked build the tests
/// run, so a part missing there only shows when someone drops a zip.</summary>
static class SmokeTest
{
    /// <summary>Makes a mod in a stand-in game, zips it the way "Make a zip of all mods" does, drops that zip
    /// on a second stand-in game and puts it in, all in a temporary folder.</summary>
    /// <returns>Null when it all worked, else what went wrong.</returns>
    public static string? CheckModFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), "rounds-mod-loader-smoke-" + Guid.NewGuid().ToString("N"));
        var isGameRunning = Installer.IsGameRunning;
        try
        {
            var from = MakeGame(Path.Combine(root, "from"));
            var to = MakeGame(Path.Combine(root, "to"));
            var dll = Path.Combine(from.Plugins, "SmokeMod", "SmokeMod.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(dll)!);
            using (var mod = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("SmokeMod", new Version(1, 0)), "SmokeMod", ModuleKind.Dll))
                mod.Write(dll);

            var zip = Path.Combine(root, "mods.zip");
            Exporter.Export(from, InstalledMods.Scan(from), zip, complete: true);
            using var staging = Importer.Stage(new[] { zip });
            var plan = Planner.Plan(to, staging);
            Installer.IsGameRunning = () => false; // only the stand-in games are changed
            var result = Installer.Apply(plan);
            if (!result.Ok) return "putting the mod in failed: " + string.Join(" ", result.Lines);
            var arrived = Path.Combine(to.Plugins, "SmokeMod", "SmokeMod.dll");
            if (!File.Exists(arrived) || !File.ReadAllBytes(arrived).AsSpan().SequenceEqual(File.ReadAllBytes(dll)))
                return "the mod didn't arrive in the second game";
            return null;
        }
        catch (Exception ex)
        {
            // Where the runtime looks for the app's parts, for the build log.
            var trusted = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            var compression = trusted.FirstOrDefault(p => Path.GetFileName(p) == "System.IO.Compression.dll");
            return $"{ex}\napp folder: {AppContext.BaseDirectory}  program: {Environment.ProcessPath}\n" +
                   $"{trusted.Length} trusted assemblies; System.IO.Compression.dll: {compression ?? "not among them"}";
        }
        finally
        {
            Installer.IsGameRunning = isGameRunning;
            try { Directory.Delete(root, recursive: true); }
            catch (Exception) { }
        }
    }

    static GameInstall MakeGame(string dir)
    {
        Directory.CreateDirectory(Path.Combine(dir, "BepInEx", "core"));
        Directory.CreateDirectory(Path.Combine(dir, "BepInEx", "plugins"));
        File.WriteAllText(Path.Combine(dir, "ROUNDS.exe"), "");
        return GameInstall.TryOpen(dir, out var problem) ?? throw new InvalidOperationException(problem);
    }
}
