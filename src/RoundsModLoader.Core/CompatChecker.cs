using Mono.Cecil;

namespace RoundsModLoader.Core;

/// <summary>What a mod uses that isn't there: whole assemblies (usually another mod it needs), or
/// members of the game that this version of ROUNDS doesn't have.</summary>
public sealed record CompatResult(IReadOnlyList<string> MissingAssemblies, IReadOnlyList<string> MissingMembers)
{
    public bool Ok => MissingAssemblies.Count == 0 && MissingMembers.Count == 0;
}

/// <summary>Checks, without running anything, that a mod's DLL fits the game: every assembly it uses can
/// be found, and every member of the game it uses exists. Anything that fails here would fail when the
/// game loads the mod (TypeLoadException, MissingMethodException, MissingFieldException).</summary>
public static class CompatChecker
{
    // Members are only checked in the game's own assemblies: those are what change between ROUNDS versions.
    static readonly string[] GameAssemblies = { "Assembly-CSharp", "Assembly-CSharp-firstpass", "PhotonRealtime", "PhotonUnityNetworking" };

    public static CompatResult Check(string dll, IAssemblyResolver resolver)
    {
        var missingAssemblies = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        ModuleDefinition module;
        try
        {
            module = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = resolver, InMemory = true });
        }
        catch (BadImageFormatException)
        {
            // Not a .NET assembly (a native library, or not a DLL at all): BepInEx doesn't load it as a plugin.
            return new CompatResult(Array.Empty<string>(), Array.Empty<string>());
        }

        using (module)
        {
            foreach (var asmRef in module.AssemblyReferences)
                if (Safe(() => resolver.Resolve(asmRef)) == null)
                    missingAssemblies.Add(asmRef.Name);

            // Every type must resolve, the base library's too (a wrong scope only shows up at load time).
            foreach (var type in module.GetTypeReferences())
            {
                if (type.Scope is AssemblyNameReference a && missingAssemblies.Contains(a.Name)) continue;
                if (Safe(() => type.Resolve()) == null)
                    missing.Add($"type {type.FullName}");
            }

            foreach (var member in module.GetMemberReferences())
            {
                var scope = Safe(() => member.DeclaringType?.GetElementType()?.Scope?.Name);
                if (scope == null || !GameAssemblies.Contains(scope)) continue;
                object? resolved = member switch
                {
                    MethodReference m => Safe(() => m.Resolve()),
                    FieldReference f => Safe(() => f.Resolve()),
                    _ => "not checked",
                };
                if (resolved == null)
                    missing.Add($"{(member is MethodReference ? "method" : "field")} {member.FullName}");
            }

            // Harmony patches name the game method they change by string, so a renamed one only fails at load.
            foreach (var type in module.GetTypes())
            {
                var classAttr = type.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name == "HarmonyPatch");
                var attrs = new[] { classAttr }
                    .Concat(type.Methods.SelectMany(m => m.CustomAttributes).Where(a => a.AttributeType.Name == "HarmonyPatch"))
                    .Where(a => a != null);
                TypeReference? targetType = null;
                string? targetName = null;
                foreach (var attr in attrs)
                {
                    var args = Safe(() => attr!.ConstructorArguments) ?? (IList<CustomAttributeArgument>)Array.Empty<CustomAttributeArgument>();
                    targetType = args.Select(a => a.Value).OfType<TypeReference>().FirstOrDefault() ?? targetType;
                    targetName = args.Select(a => a.Value).OfType<string>().FirstOrDefault() ?? targetName;
                }
                if (targetType == null || targetName == null || !GameAssemblies.Contains(targetType.Scope?.Name ?? "")) continue;
                var resolved = Safe(() => targetType.Resolve());
                if (resolved != null && !resolved.Methods.Any(m => m.Name == targetName) && !resolved.Properties.Any(p => p.Name == targetName))
                    missing.Add($"patch {type.FullName} -> {targetType.Name}.{targetName} (no such method)");
            }
        }
        return new CompatResult(missingAssemblies.ToList(), missing.ToList());
    }

    static T? Safe<T>(Func<T?> f) where T : class
    {
        try { return f(); }
        catch (Exception) { return null; }
    }
}
