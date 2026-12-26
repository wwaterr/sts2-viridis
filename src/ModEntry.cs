using MegaCrit.Sts2.Core.Modding;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using Viridis.Config;

namespace Viridis;

[ModInitializer(nameof(Initialize))]
public class ModEntry
{
    public const string ModId = "Viridis";

    public const string ResPath = $"res://{ModId}";

    private static Harmony? _harmony;

    public static void Initialize()
    {
        ViridisSettings.Initialize();
        Cards.CultivationMastery.RegisterProgress();
        try
        {
            Cultivate.ReadyExtraHand.Register();
        }
        catch (Exception ex)
        {
            Log.Warn($"[Viridis] Extra-hand registration failed, using original ready area: {ex}");
        }

        try
        {
            _harmony = new Harmony(ModId);
            _harmony.PatchAll(typeof(ModEntry).Assembly);
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModId}] Harmony PatchAll failed: {ex}");
            throw;
        }

        if (!ViridisSettings.IsInitialized)
            throw new InvalidOperationException("Viridis settings initialization failed.");

        Log.Info($"[{ModId}] Viridis Demo initialized.");
    }
}
