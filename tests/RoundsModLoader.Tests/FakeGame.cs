using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;
using RoundsModLoader.Core;

namespace RoundsModLoader.Tests;

/// <summary>A made-up modded ROUNDS in a temporary folder: a game binary, a stand-in for the game's code
/// (Assembly-CSharp.dll with a Player class) and for BepInEx (its plugin attributes), and empty mod folders.
/// Mods for it are built on the spot with Mono.Cecil.</summary>
sealed class FakeGame : IDisposable
{
    public string Dir { get; }
    public string Root { get; }
    public string Drops { get; }
    public GameInstall Game { get; private set; }
    public string BepInExDll { get; }
    public string GameDll { get; }

    static string RuntimeDir => Path.GetDirectoryName(typeof(object).Assembly.Location)!;

    public FakeGame(bool mac = false)
    {
        Dir = Path.Combine(Path.GetTempPath(), "rml-tests", Guid.NewGuid().ToString("N"));
        Root = Path.Combine(Dir, "ROUNDS Modded");
        Drops = Path.Combine(Dir, "drops");
        Directory.CreateDirectory(Drops);

        string managed;
        // With the files BepInEx brings the mods in through: run_bepinex.sh and libdoorstop.dylib on a Mac,
        // winhttp.dll on Windows.
        if (mac)
        {
            managed = Path.Combine(Root, "ROUNDS.app", "Contents", "Resources", "Data", "Managed");
            Directory.CreateDirectory(Path.Combine(Root, "ROUNDS.app", "Contents", "MacOS"));
            File.WriteAllText(Path.Combine(Root, "run_bepinex.sh"), "#!/bin/sh\nexit 1\n");
            File.WriteAllText(Path.Combine(Root, "libdoorstop.dylib"), "not really a library");
        }
        else
        {
            managed = Path.Combine(Root, "ROUNDS_Data", "Managed");
            Directory.CreateDirectory(Root);
            File.WriteAllText(Path.Combine(Root, "ROUNDS.exe"), "not really a game");
            File.WriteAllText(Path.Combine(Root, "winhttp.dll"), "not really a library");
        }
        Directory.CreateDirectory(managed);
        foreach (var d in new[] { "core", "plugins", "config" })
            Directory.CreateDirectory(Path.Combine(Root, "BepInEx", d));

        BepInExDll = Path.Combine(Root, "BepInEx", "core", "BepInEx.dll");
        GameDll = Path.Combine(managed, "Assembly-CSharp.dll");
        WriteBepInEx(BepInExDll);
        WriteGame(GameDll);
        Game = Open();
    }

    GameInstall Open()
    {
        var g = GameInstall.TryOpen(Root, out var problem) ?? throw new InvalidOperationException(problem);
        g.ExtraSearchDirectories.Add(RuntimeDir); // a real game has the base library in its Managed folder
        return g;
    }

    public void Dispose()
    {
        try { Directory.Delete(Dir, recursive: true); } catch (Exception) { }
    }

    public string Plugins => Game.Plugins;

    /// <summary>Builds a mod DLL. It calls Player.<paramref name="calls"/>() (Jump exists; anything else
    /// doesn't), and optionally a method in another mod's assembly.</summary>
    public string MakeMod(string dir, string assemblyName, string guid, string name, string version,
        (string Guid, int Flags)[]? deps = null, string calls = "Jump", string? usesAssembly = null, string? fileName = null)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName ?? assemblyName + ".dll");
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(BepInExDll)!);
        resolver.AddSearchDirectory(Path.GetDirectoryName(GameDll)!);
        resolver.AddSearchDirectory(RuntimeDir);
        if (usesAssembly != null) resolver.AddSearchDirectory(Path.GetDirectoryName(usesAssembly)!);

        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(assemblyName, new Version(1, 0, 0, 0)), assemblyName,
            new ModuleParameters { Kind = ModuleKind.Dll, AssemblyResolver = resolver });
        var m = asm.MainModule;
        using var bep = ModuleDefinition.ReadModule(BepInExDll, new ReaderParameters { AssemblyResolver = resolver });
        using var game = ModuleDefinition.ReadModule(GameDll, new ReaderParameters { AssemblyResolver = resolver });

        var type = new TypeDefinition("Mods", assemblyName.Replace('.', '_') + "Plugin", TypeAttributes.Public | TypeAttributes.Class, m.TypeSystem.Object);
        var plugin = new CustomAttribute(m.ImportReference(bep.GetType("BepInEx.BepInPlugin").Methods.First(x => x.IsConstructor)));
        foreach (var s in new[] { guid, name, version })
            plugin.ConstructorArguments.Add(new CustomAttributeArgument(m.TypeSystem.String, s));
        type.CustomAttributes.Add(plugin);
        foreach (var (depGuid, flags) in deps ?? Array.Empty<(string, int)>())
        {
            var ctor = m.ImportReference(bep.GetType("BepInEx.BepInDependency").Methods.First(x => x.IsConstructor && x.Parameters.Count == 2));
            var a = new CustomAttribute(ctor);
            a.ConstructorArguments.Add(new CustomAttributeArgument(m.TypeSystem.String, depGuid));
            a.ConstructorArguments.Add(new CustomAttributeArgument(m.ImportReference(bep.GetType("BepInEx.DependencyFlags")), flags));
            type.CustomAttributes.Add(a);
        }

        var player = m.ImportReference(game.GetType("Player"));
        var run = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.Static, m.TypeSystem.Void);
        run.Parameters.Add(new ParameterDefinition(player));
        var il = run.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Callvirt, new MethodReference(calls, m.TypeSystem.Void, player) { HasThis = true });
        if (usesAssembly != null)
        {
            using var other = ModuleDefinition.ReadModule(usesAssembly, new ReaderParameters { AssemblyResolver = resolver });
            var helper = other.Types.First(t => t.Methods.Any(x => x.Name == "Help"));
            il.Emit(OpCodes.Call, m.ImportReference(helper.Methods.First(x => x.Name == "Help")));
        }
        il.Emit(OpCodes.Ret);
        type.Methods.Add(run);
        m.Types.Add(type);

        if (usesAssembly == null)
        {
            // Something other mods can use: a static Help() method.
            var helperType = new TypeDefinition("Mods", assemblyName.Replace('.', '_') + "Api", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed, m.TypeSystem.Object);
            var help = new MethodDefinition("Help", MethodAttributes.Public | MethodAttributes.Static, m.TypeSystem.Void);
            help.Body.GetILProcessor().Emit(OpCodes.Ret);
            helperType.Methods.Add(help);
            m.Types.Add(helperType);
        }

        asm.Write(path);
        asm.Dispose();
        resolver.Dispose();
        return path;
    }

    /// <summary>A fingerprint of everything under BepInEx: paths and contents.</summary>
    public string Snapshot()
    {
        var bep = Path.Combine(Root, "BepInEx");
        using var sha = SHA256.Create();
        var lines = Directory.GetFiles(bep, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(bep, f).Replace('\\', '/') + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))))
            .Concat(Directory.GetDirectories(bep, "*", SearchOption.AllDirectories).Select(d => Path.GetRelativePath(bep, d).Replace('\\', '/') + "/"))
            .OrderBy(l => l, StringComparer.Ordinal);
        return string.Join("\n", lines);
    }

    static void WriteBepInEx(string path)
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("BepInEx", new Version(5, 4, 23, 0)), "BepInEx", ModuleKind.Dll);
        var m = asm.MainModule;
        var attribute = new TypeReference("System", "Attribute", m, m.TypeSystem.CoreLibrary);
        var enumBase = new TypeReference("System", "Enum", m, m.TypeSystem.CoreLibrary);

        var plugin = new TypeDefinition("BepInEx", "BepInPlugin", TypeAttributes.Public | TypeAttributes.Class, attribute);
        plugin.Methods.Add(Ctor(m, attribute, m.TypeSystem.String, m.TypeSystem.String, m.TypeSystem.String));
        m.Types.Add(plugin);

        var flags = new TypeDefinition("BepInEx", "DependencyFlags", TypeAttributes.Public | TypeAttributes.Sealed, enumBase);
        flags.Fields.Add(new FieldDefinition("value__", FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName, m.TypeSystem.Int32));
        foreach (var (n, v) in new[] { ("HardDependency", 1), ("SoftDependency", 2) })
            flags.Fields.Add(new FieldDefinition(n, FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.HasDefault, flags) { Constant = v });
        m.Types.Add(flags);

        var dep = new TypeDefinition("BepInEx", "BepInDependency", TypeAttributes.Public | TypeAttributes.Class, attribute);
        dep.Methods.Add(Ctor(m, attribute, m.TypeSystem.String, flags));
        dep.Methods.Add(Ctor(m, attribute, m.TypeSystem.String));
        m.Types.Add(dep);
        asm.Write(path);
        asm.Dispose();
    }

    static void WriteGame(string path)
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("Assembly-CSharp", new Version(0, 0, 0, 0)), "Assembly-CSharp", ModuleKind.Dll);
        var m = asm.MainModule;
        var player = new TypeDefinition("", "Player", TypeAttributes.Public | TypeAttributes.Class, m.TypeSystem.Object);
        player.Methods.Add(Ctor(m, m.TypeSystem.Object));
        var jump = new MethodDefinition("Jump", MethodAttributes.Public, m.TypeSystem.Void);
        jump.Body.GetILProcessor().Emit(OpCodes.Ret);
        player.Methods.Add(jump);
        m.Types.Add(player);
        asm.Write(path);
        asm.Dispose();
    }

    static MethodDefinition Ctor(ModuleDefinition m, TypeReference baseType, params TypeReference[] parameters)
    {
        var ctor = new MethodDefinition(".ctor",
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, m.TypeSystem.Void);
        foreach (var p in parameters) ctor.Parameters.Add(new ParameterDefinition(p));
        var il = ctor.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, new MethodReference(".ctor", m.TypeSystem.Void, baseType) { HasThis = true });
        il.Emit(OpCodes.Ret);
        return ctor;
    }
}
