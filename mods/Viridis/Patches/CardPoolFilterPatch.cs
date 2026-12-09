using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using Viridis.Config;
using Viridis.Pools;

namespace Viridis.Patches;

/// <summary>
/// 从 res://Viridis/data/card_pools.json 加载牌池 1（主支）与牌池 2（修改支）成员列表，
/// 配合模组设置控制游戏内奖励、商店、变化与栽培收获等可获得卡牌。
/// </summary>
public static class ViridisCardPoolConfig
{
    private const string PoolsPath = $"{ModEntry.ResPath}/data/card_pools.json";

    private static readonly object _loadLock = new();
    private static bool _loaded;
    private static HashSet<string> _pool1 = new(StringComparer.Ordinal);
    private static HashSet<string> _pool2 = new(StringComparer.Ordinal);

    private static void EnsureLoaded()
    {
        if (_loaded)
            return;

        lock (_loadLock)
        {
            if (_loaded)
                return;

            var p1 = new HashSet<string>(StringComparer.Ordinal);
            var p2 = new HashSet<string>(StringComparer.Ordinal);

            try
            {
                if (Godot.FileAccess.FileExists(PoolsPath))
                {
                    string json = Godot.FileAccess.GetFileAsString(PoolsPath);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("pool1", out var el1) && el1.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in el1.EnumerateArray())
                        {
                            if (item.GetString() is { Length: > 0 } name)
                                p1.Add(name);
                        }
                    }
                    if (doc.RootElement.TryGetProperty("pool2", out var el2) && el2.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in el2.EnumerateArray())
                        {
                            if (item.GetString() is { Length: > 0 } name)
                                p2.Add(name);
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

            _pool1 = p1;
            _pool2 = p2;
            _loaded = true;
        }
    }

    public static bool IsInActivePool(CardModel card)
    {
        EnsureLoaded();
        var set = ViridisSettings.ActiveCardPool == ObtainableCardPool.Pool1 ? _pool1 : _pool2;
        if (set.Count == 0)
            return true;

        return set.Contains(card.GetType().Name);
    }
}

/// <summary>
/// 过滤 ViridisCardPool.GetUnlockedCards，使奖励、商店、变化、事件与战斗随机生成遵循所选牌池（牌池 1 / 牌池 2）。
/// </summary>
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
