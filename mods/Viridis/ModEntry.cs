using System.Reflection;
using System.Runtime.Loader;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using STS2RitsuLib.Interop;
using STS2RitsuLib.Settings;
using Viridis.Config;

namespace Viridis;

[ModInitializer(nameof(Initialize))]
public class ModEntry
{
    public const string ModId = "Viridis";
    public const string ResPath = $"res://{ModId}";

    public static void Initialize()
    {
        var mode = ViridisMode.Load();
        var dir = ModPaths.Directory;
        var stem = mode == ViridisVersion.B ? "ViridisB" : "ViridisMain";
        var pckPath = Path.Combine(dir, stem + ".pck");
        var dllPath = Path.Combine(dir, stem + ".dll");

        if (mode == ViridisVersion.B && (!File.Exists(pckPath) || !File.Exists(dllPath)))
        {
            Log.Warn($"[Viridis] B incomplete: {pckPath} exists={File.Exists(pckPath)}, {dllPath} exists={File.Exists(dllPath)}. Falling back to Main.");
            mode = ViridisVersion.Main;
            pckPath = Path.Combine(dir, "ViridisMain.pck");
            dllPath = Path.Combine(dir, "ViridisMain.dll");
        }

        if (!File.Exists(pckPath) || !File.Exists(dllPath))
        {
            Log.Error($"[Viridis] Cannot load {mode}: {pckPath} exists={File.Exists(pckPath)}, {dllPath} exists={File.Exists(dllPath)}.");
            return;
        }

        if (!ProjectSettings.LoadResourcePack(pckPath, true))
        {
            Log.Error($"[Viridis] Failed to mount PCK '{pckPath}'.");
            return;
        }

        Log.Info($"[Viridis] Mounted {Path.GetFileName(pckPath)} ({mode}); loading {Path.GetFileName(dllPath)}.");

        Assembly content;
        try
        {
            var loadContext = AssemblyLoadContext.GetLoadContext(typeof(ModEntry).Assembly) ?? AssemblyLoadContext.Default;
            content = loadContext.LoadFromAssemblyPath(dllPath);
        }
        catch (Exception ex)
        {
            Log.Error($"[Viridis] Failed to load content assembly '{dllPath}': {ex}");
            return;
        }

        try
        {
            ModTypeDiscoveryHub.RegisterModAssembly(ModId, content);
        }
        catch (Exception ex)
        {
            Log.Error($"[Viridis] Failed to register content assembly: {ex}");
            return;
        }

        try
        {
            var entry = content.GetType("Viridis.ModEntry", throwOnError: true)!;
            var init = entry.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);
            if (init is null || init.ReturnType != typeof(void))
                throw new MissingMethodException(entry.FullName, "static void Initialize()");
            init.Invoke(null, null);
        }
        catch (Exception ex)
        {
            Log.Error($"[Viridis] Content Initialize failed: {ex}");
            RegisterModeSettings(); // Allow recovery on the next launch.
            return;
        }

        if (!RegisterModeSettings())
            return;
        Log.Info($"[Viridis] Loader initialized. Version={mode}.");
    }

    private static bool RegisterModeSettings()
    {
        try
        {
            ModSettingsRegistry.Register(ModId, page =>
            {
                page.WithModDisplayName(ModSettingsText.Literal("小松绿 Viridis"))
                    .WithTitle(ModSettingsText.Literal("版本选择"))
                    .WithDescription(ModSettingsText.Literal("选择下次启动时运行主版本或 B 版分支。切换后需要重启游戏。"))
                    .AddSection("version", section =>
                    {
                        section.WithTitle(ModSettingsText.Literal("运行版本"))
                            .WithDescription(ModSettingsText.Literal("主版本与 B 版分支使用同一角色和卡牌 ID，切换 B 版后建议新建存档。"))
                            .AddButton(
                                "use_main",
                                ModSettingsText.Literal("使用主版本"),
                                ModSettingsText.Literal("切换"),
                                () => ViridisMode.Set(ViridisVersion.Main),
                                ModSettingsButtonTone.Normal,
                                ModSettingsText.Literal("重启游戏后生效。"))
                            .AddButton(
                                "use_b",
                                ModSettingsText.Literal("使用 B 版分支"),
                                ModSettingsText.Literal("切换"),
                                () => ViridisMode.Set(ViridisVersion.B),
                                ModSettingsButtonTone.Accent,
                                ModSettingsText.Literal("重启游戏后生效；B 版卡池与卡牌效果不同。"));
                    });
            }, "viridis_mode");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error($"[Viridis] RegisterModeSettings failed: {ex}");
            return false;
        }
    }
}
