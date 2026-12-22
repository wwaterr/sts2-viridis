using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cultivate;
using ViridisCombat;

namespace Viridis.Patches;

/// <summary>
/// 合并同一时间点（回合开始 / 单张出牌结算）触发的多次手牌栽培为一次区间多选（Min..Max）。
/// 强制栽培同时增加 Min 与 Max；考子溢流带来的非强制栽培仅增加 Max。
/// </summary>
[HarmonyPatch(typeof(Hook), nameof(Hook.AfterPlayerTurnStart))]
public static class CultivateTurnStartBatchPatch
{
    [HarmonyPrefix]
    public static void Prefix(Player player, out bool __state)
    {
        __state = CombatVariant.Owns(player);
        if (__state)
            CultivateSystem.BeginHandCultivateBatch(player);
    }

    [HarmonyPostfix]
    public static void Postfix(PlayerChoiceContext choiceContext, Player player, bool __state, ref Task __result)
    {
        if (!__state)
            return;

        __result = WrapAsync(__result, choiceContext, player);
    }

    private static async Task WrapAsync(Task original, PlayerChoiceContext choiceContext, Player player)
    {
        try
        {
            await original;
        }
        catch
        {
            CultivateSystem.AbortHandCultivateBatch(player);
            throw;
        }

        await CultivateSystem.EndAndFlushHandCultivateBatch(choiceContext, player);
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
public static class CultivateCardPlayBatchPatch
{
    [HarmonyPrefix]
    public static void Prefix(CardModel __instance, out Player? __state)
    {
        var owner = __instance.Owner;
        if (owner is not null && CombatVariant.Owns(owner))
        {
            CultivateSystem.BeginHandCultivateBatch(owner);
            __state = owner;
        }
        else
        {
            __state = null;
        }
    }

    [HarmonyPostfix]
    public static void Postfix(PlayerChoiceContext choiceContext, Player? __state, ref Task __result)
    {
        if (__state is null)
            return;

        __result = WrapAsync(__result, choiceContext, __state);
    }

    private static async Task WrapAsync(Task original, PlayerChoiceContext choiceContext, Player player)
    {
        try
        {
            await original;
        }
        catch
        {
            CultivateSystem.AbortHandCultivateBatch(player);
            throw;
        }

        await CultivateSystem.EndAndFlushHandCultivateBatch(choiceContext, player);
    }
}
