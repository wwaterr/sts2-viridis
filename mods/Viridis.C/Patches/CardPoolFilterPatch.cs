using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using Viridis.Pools;

namespace Viridis.Patches;

/// <summary>Only B reads this allowlist. It also applies to random harvests.</summary>
public static class ViridisCardPoolConfig
{
    private const string PoolsPath = "res://Viridis/C/data/card_pools.json";

    private static readonly object _loadLock = new();
    private static bool _loaded;
    private static HashSet<string> _pool = new(StringComparer.Ordinal);

    private static void EnsureLoaded()
    {
        if (_loaded)
            return;

        lock (_loadLock)
        {
            if (_loaded)
                return;

            var pool = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                if (Godot.FileAccess.FileExists(PoolsPath))
                {
                    string json = Godot.FileAccess.GetFileAsString(PoolsPath);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("pool2", out var el) && el.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in el.EnumerateArray())
                        {
                            if (item.GetString() is { Length: > 0 } name)
                                pool.Add(name);
                        }
                    }
                }
                else
                {
                    Log.Warn($"[{ModEntry.ModId}] {PoolsPath} not found; card pool filtering disabled.");
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[{ModEntry.ModId}] Failed to parse {PoolsPath}: {ex}");
            }

            _pool = pool;
            _loaded = true;
        }
    }

    public static bool IsInActivePool(CardModel card)
    {
        EnsureLoaded();
        if (_pool.Count == 0)
            return true;
        return _pool.Contains(card.GetType().Name);
    }
}

/// <summary>Filter the B pool returned for rewards, shops and transformations.</summary>
[HarmonyPatch(typeof(CardPoolModel), nameof(CardPoolModel.GetUnlockedCards))]
public static class ViridisCardPoolGetUnlockedCardsPatch
{
    [HarmonyPostfix]
    public static void Postfix(CardPoolModel __instance, ref IEnumerable<CardModel> __result)
    {
        if (__instance is not ViridisCardPool || __result is null)
            return;

        __result = __result.Where(ViridisCardPoolConfig.IsInActivePool).ToList();
    }
}
