using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using Viridis.Config;

namespace Viridis;

public class ModEntry
{
    public const string ModId = "Viridis";

    public const string ResPath = $"res://{ModId}/B";

    private static Harmony? _harmony;

    public static void Initialize()
    {
        ViridisSettings.Initialize();

        try
        {
            _harmony = new Harmony($"{ModId}.C");
            _harmony.PatchAll(typeof(ModEntry).Assembly);
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModId}] Harmony PatchAll failed: {ex}");
            throw;
        }

        if (!ViridisSettings.IsInitialized)
            throw new InvalidOperationException("Viridis settings initialization failed.");

        Log.Info($"[{ModId}] C content initialized.");
    }
}
