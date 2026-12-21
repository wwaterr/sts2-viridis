using System.Reflection;
using System.Runtime.Loader;
using Godot;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using STS2RitsuLib.Interop;
using Viridis.Selection;

namespace Viridis;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public const string ModId = "Viridis";

    // All models must exist before RitsuLib freezes its registries and the game
    // builds the serialization cache. The lobby chooses the model for each run.
    public static void Initialize()
    {
        var dir = ModPaths.Directory;
        var context = AssemblyLoadContext.GetLoadContext(typeof(ModEntry).Assembly)
            ?? AssemblyLoadContext.Default;
        // Each deck has its own art. Animation resources are mounted once for all three.
        string[] packs = ["ViridisMain.pck", "ViridisB.pck", "ViridisC.pck"];
        string[] libraries = ["ViridisMain.dll", "ViridisB.dll", "ViridisC.dll"];
        foreach (var file in packs.Concat(libraries))
        {
            var path = Path.Combine(dir, file);
            if (!File.Exists(path))
                throw new FileNotFoundException($"[Viridis] Incomplete installation. Missing {file}.", path);
        }

        foreach (var file in packs)
        {
            var pack = Path.Combine(dir, file);
            if (!ProjectSettings.LoadResourcePack(pack, true))
                throw new InvalidOperationException($"[Viridis] Failed to load {pack}.");
        }

        var assemblies = libraries.Select(file => context.LoadFromAssemblyPath(Path.Combine(dir, file))).ToArray();
        var mainType = assemblies[0].GetType("Viridis.Characters.ViridisCharacter", throwOnError: true)!;
        var altType = assemblies[1].GetType("Viridis.Characters.AltViridisCharacter", throwOnError: true)!;
        var fusionType = assemblies[2].GetType("Viridis.Characters.FusionViridisCharacter", throwOnError: true)!;
        foreach (var assembly in assemblies)
        {
            if (assembly.GetName().Version != typeof(ModEntry).Assembly.GetName().Version)
                throw new InvalidOperationException($"[Viridis] Mixed package versions in {dir}. Reinstall all components.");
            ModTypeDiscoveryHub.RegisterModAssembly(ModId, assembly);
        }

        foreach (var assembly in assemblies)
        {
            var entry = assembly.GetType("Viridis.ModEntry", throwOnError: true)!;
            var init = entry.GetMethod(nameof(Initialize), BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);
            if (init?.ReturnType != typeof(void))
                throw new MissingMethodException(entry.FullName, "static void Initialize()");
            init.CreateDelegate<Action>()();
        }
        SingleplayerSelector.Install(mainType, altType, fusionType);
        Log.Info("[Viridis] Three character models loaded. Standard singleplayer A/B/C selector ready.");
    }
}
