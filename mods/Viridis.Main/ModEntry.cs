using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using Viridis.Config;

namespace Viridis;

/// <summary>MOD 鍏ュ彛锛氬唴瀹规敞鍐岀敱 RitsuLib 鐨勭壒鎬ф壂鎻忓畬鎴愶紝杩欓噷鍒濆鍖栨ā缁勯厤缃笌 Harmony 琛ヤ竵銆?/summary>
public class ModEntry
{
    public const string ModId = "Viridis";

    /// <summary>妯＄粍 PCK 鍐呯殑璧勬簮鏍硅矾寰勩€?/summary>
    public const string ResPath = $"res://{ModId}";

    private static Harmony? _harmony;

    public static void Initialize()
    {
        ViridisSettings.Initialize();

        try
        {
            _harmony = new Harmony($"{ModId}.DustyTomeFallback");
            _harmony.PatchAll(typeof(ModEntry).Assembly);
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModId}] Harmony PatchAll failed: {ex}");
            throw;
        }

        if (!ViridisSettings.IsInitialized)
            throw new InvalidOperationException("Viridis settings initialization failed.");

        Log.Info($"[{ModId}] Initialize() called - character scaffold loaded.");
    }
}