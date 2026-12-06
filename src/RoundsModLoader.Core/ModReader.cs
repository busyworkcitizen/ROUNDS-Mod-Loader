using Mono.Cecil;

namespace RoundsModLoader.Core;

/// <summary>Reads which BepInEx plugins a DLL declares, without loading it.</summary>
public static class ModReader
{
    /// <summary>Every plugin in every DLL under a folder.</summary>
    public static IReadOnlyList<PluginInfo> ReadAll(string dir, IAssemblyResolver resolver)
    {
        var list = new List<PluginInfo>();
        foreach (var dll in FileUtil.ModFiles(dir).Where(IsDll))
            list.AddRange(ReadPlugins(dll, resolver));
        return list;
    }

    /// <summary>The [BepInPlugin] classes in a DLL. Empty for a library, or a file that isn't a .NET assembly.</summary>
    public static IReadOnlyList<PluginInfo> ReadPlugins(string dll, IAssemblyResolver resolver)
    {
        try
        {
            using var module = ModuleDefinition.ReadModule(dll, new ReaderParameters
            {
                AssemblyResolver = resolver,
                InMemory = true, // so the file isn't kept open
            });
            var list = new List<PluginInfo>();
            foreach (var type in module.GetTypes())
            {
                if (!type.HasCustomAttributes) continue;
                var plugin = type.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == "BepInEx.BepInPlugin");
                if (plugin == null) continue;
                var args = SafeArgs(plugin);
                if (args.Count < 3) continue;
                var deps = new List<Dependency>();
                foreach (var a in type.CustomAttributes.Where(a => a.AttributeType.FullName == "BepInEx.BepInDependency"))
                {
                    var dargs = SafeArgs(a);
                    if (dargs.Count == 0 || dargs[0].Value is not string guid) continue;
                    deps.Add(new Dependency(guid, IsHard(dargs)));
                }
                list.Add(new PluginInfo(Text(args[0]), Text(args[1]), Text(args[2]), dll, deps));
            }
            return list;
        }
        catch (Exception)
        {
            return Array.Empty<PluginInfo>();
        }
    }

    internal static bool IsDll(string path) => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

    static IList<CustomAttributeArgument> SafeArgs(CustomAttribute a)
    {
        try { return a.ConstructorArguments; }
        catch (Exception) { return Array.Empty<CustomAttributeArgument>(); }
    }

    static string Text(CustomAttributeArgument a) => a.Value as string ?? a.Value?.ToString() ?? "";

    // BepInDependency(guid) and BepInDependency(guid, minimumVersion) are hard dependencies;
    // BepInDependency(guid, flags) is hard when flags has DependencyFlags.HardDependency (1).
    static bool IsHard(IList<CustomAttributeArgument> args)
    {
        if (args.Count < 2 || args[1].Value is string) return true;
        try { return (Convert.ToInt32(args[1].Value) & 1) != 0; }
        catch (Exception) { return true; }
    }
}
