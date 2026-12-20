using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using Viridis.Cultivate;

namespace Viridis.Patches;

/// <summary>
/// 合并同一时间点（回合开始 / 回合结束）触发的多次手牌栽培为一次多选。
/// </summary>
[HarmonyPatch(typeof(Hook), nameof(Hook.AfterPlayerTurnStart))]
public static class CultivateTurnStartBatchPatch
{
    [HarmonyPrefix]
    public static void Prefix(Player player)
        => CultivateSystem.BeginHandCultivateBatch(player);

    [HarmonyPostfix]
    public static void Postfix(PlayerChoiceContext choiceContext, Player player, ref Task __result)
        => __result = WrapAsync(__result, choiceContext, player);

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

[HarmonyPatch(typeof(Hook), nameof(Hook.BeforeSideTurnEnd))]
public static class CultivateTurnEndBatchPatch
{
    [HarmonyPrefix]
    public static void Prefix(CombatSide side, IEnumerable<Creature> participants, out List<Player>? __state)
    {
        if (side != CombatSide.Player)
        {
            __state = null;
            return;
        }

        var players = participants
            .Select(c => c.Player)
            .OfType<Player>()
            .Distinct()
            .ToList();

        foreach (var p in players)
            CultivateSystem.BeginHandCultivateBatch(p);

        __state = players;
    }

    [HarmonyPostfix]
    public static void Postfix(Action? beforeWaitingForChoices, List<Player>? __state, ref Task __result)
    {
        if (__state is null || __state.Count == 0)
            return;

        __result = WrapAsync(__result, __state, beforeWaitingForChoices);
    }

    private static async Task WrapAsync(
        Task original,
        List<Player> players,
        Action? beforeWaitingForChoices)
    {
        try
        {
            await original;
        }
        catch
        {
            foreach (var p in players)
                CultivateSystem.AbortHandCultivateBatch(p);
            throw;
        }

        foreach (var p in players)
        {
            if (CultivateSystem.HasPendingHandCultivate(p))
                beforeWaitingForChoices?.Invoke();

            await CultivateSystem.EndAndFlushHandCultivateBatch(null, p);
        }
    }
}
