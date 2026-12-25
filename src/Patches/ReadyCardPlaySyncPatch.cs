using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Viridis.Cultivate;

namespace Viridis.Patches;

/// <summary>
/// 将栽培区「待收获」卡牌接入游戏原生的 NetCombatCard / PlayCardAction 联机同步管线，
/// 使单机与联机模式下打出待收获牌均由所有客户端一致执行。
/// </summary>
[HarmonyPatch(typeof(NetCombatCard), nameof(NetCombatCard.FromModel))]
public static class ReadyCardNetCombatCardPatch
{
    [HarmonyPrefix]
    public static bool Prefix(CardModel card, ref NetCombatCard __result)
    {
        if (card is null || !card.IsMutable)
            return true;

        card = CultivateHandSelection.OriginalOf(card);
        if (!CultivateSystem.IsReadyCard(card))
            return true;

        var owner = card.Owner;
        if (owner is null)
            return true;

        CultivateSystem.RegisterReadyCardForCombat(owner, card);
        __result = NetCombatCard.ForTesting(NetCombatCardDb.Instance.GetCardId(card));
        return false;
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.CombatState), MethodType.Getter)]
public static class ReadyCardCombatStatePatch
{
    [HarmonyPostfix]
    public static void Postfix(CardModel __instance, ref ICombatState? __result)
    {
        if (__result is not null || __instance is null || !__instance.IsMutable)
            return;

        if (CultivateSystem.IsReadyCard(__instance) || ReadyCardPlayActionPatch.IsPlayingReadyCard(__instance))
            __result = __instance.Owner?.Creature?.CombatState;
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.CanPlay), new[] { typeof(UnplayableReason), typeof(AbstractModel) }, new[] { ArgumentType.Out, ArgumentType.Out })]
public static class ReadyCardCanPlayPatch
{
    [HarmonyPostfix]
    public static void Postfix(CardModel __instance, ref bool __result, ref UnplayableReason reason, ref AbstractModel? preventer)
    {
        if (!__result || __instance is null || !__instance.IsMutable)
            return;

        if (CultivateSystem.IsReadyCard(__instance) && CultivateSystem.IsHarvestBlocked(__instance.Owner))
        {
            __result = false;
            reason = UnplayableReason.BlockedByCardLogic;
            preventer = __instance.Owner?.PlayerCombatState?.Hand.Cards.FirstOrDefault(c => c is Viridis.Cards.ForgotToWater);
        }
    }
}

[HarmonyPatch(typeof(PlayCardAction))]
public static class ReadyCardPlayActionPatch
{
    private static readonly HashSet<CardModel> PlayingReadyCards = new();

    internal static bool IsPlayingReadyCard(CardModel card) => PlayingReadyCards.Contains(card);
    [HarmonyPrefix]
    [HarmonyPatch("ExecuteAction")]
    public static bool PrefixExecute(PlayCardAction __instance, ref Task __result)
    {
        var card = __instance.NetCombatCard.ToCardModelOrNull();
        if (!CultivateSystem.TryFindReadyPlanting(__instance.Player, card, out var planting) || card is null)
            return true;

        if (__instance.TargetId == CultivateSystem.HarvestToHandTargetId)
        {
            __result = ExecuteHarvestToHandAsync(__instance, planting, card);
            return false;
        }

        __result = ExecuteReadyPlayAsync(__instance, planting, card);
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch("CancelAction")]
    public static void PostfixCancel(PlayCardAction __instance)
    {
        var card = __instance.NetCombatCard.ToCardModelOrNull();
        if (CultivateSystem.TryFindReadyPlanting(__instance.Player, card, out var planting))
        {
            CultivatePileUI.ReleasePendingPlay(planting);
            CultivatePileUI.Refresh(__instance.Player);
        }
    }

    private static async Task ExecuteReadyPlayAsync(PlayCardAction action, Planting planting, CardModel card)
    {
        var player = action.Player;
        try
        {
            if (!CombatManager.Instance.IsInProgress || player?.Creature?.CombatState is not { } combat)
            {
                action.Cancel();
                return;
            }

            Creature? target = null;
            if (action.TargetId.HasValue)
                target = await combat.GetCreatureAsync(action.TargetId.Value, 10.0);

            var field = player.Creature.GetPower<FusionCultivateFieldPower>();
            if (field is null
                || !field.Pending.Contains(planting)
                || !planting.IsReady
                || !ReferenceEquals(planting.ReadyCard, card))
            {
                action.Cancel();
                return;
            }

            if (CultivateSystem.IsHarvestBlocked(player)
                || !card.CanPlay(out var reason, out _)
                || !card.IsValidTarget(target))
            {
                Log.Warn($"[Cultivate] synced ready card play rejected: {card.Id} blocked={CultivateSystem.IsHarvestBlocked(player)}");
                action.Cancel();
                return;
            }

            PlayingReadyCards.Add(card);

            if (combat is CombatState cs && !cs.ContainsCard(card))
                cs.AddCard(card, player);

            Log.Info($"[Cultivate] playing ready card: {card.Id} (target={target?.Name ?? "none"})");
            var index = field.Pending.IndexOf(planting);
            if (index < 0)
            {
                action.Cancel();
                return;
            }
            field.Pending.RemoveAt(index);
            int energySpent, starsSpent;
            try
            {
                (energySpent, starsSpent) = await ReadyExtraHand.Spend(card);
            }
            catch
            {
                // Restore only before harvest triggers run. Never replay a harvest.
                if ((card.Pile is null || ReadyExtraHand.Contains(card)) && !field.Pending.Contains(planting))
                    field.Pending.Insert(Math.Min(index, field.Pending.Count), planting);
                action.Cancel();
                throw;
            }
            var resources = new ResourceInfo
            {
                EnergySpent = energySpent,
                EnergyValue = energySpent,
                StarsSpent = starsSpent,
                StarValue = starsSpent
            };

            var ctx = new GameActionPlayerChoiceContext(action);
            // 同步设置动作上下文，供引擎/钩子读取
            AccessTools.Property(typeof(PlayCardAction), nameof(PlayCardAction.PlayerChoiceContext))
                ?.SetValue(action, ctx);

            await CultivateSystem.CompleteHarvestEffects(ctx, player, card, planting);
            CultivatePileUI.Refresh(player);

            await card.OnPlayWrapper(ctx, target, isAutoPlay: false, resources, skipCardPileVisuals: false);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ReadyCardPlayActionPatch failed: {e}");
        }
        finally
        {
            PlayingReadyCards.Remove(card);
            CultivatePileUI.ReleasePendingPlay(planting);
            if (player is not null)
                CultivatePileUI.Refresh(player);
        }
    }

    private static async Task ExecuteHarvestToHandAsync(PlayCardAction action, Planting planting, CardModel card)
    {
        var player = action.Player;
        try
        {
            if (!CombatManager.Instance.IsInProgress || player?.Creature?.CombatState is not { } combat)
            {
                action.Cancel();
                return;
            }

            var field = player.Creature.GetPower<FusionCultivateFieldPower>();
            var hand = player.PlayerCombatState?.Hand;
            if (field is null
                || CultivateSystem.IsHarvestBlocked(player)
                || !field.Pending.Contains(planting)
                || !planting.IsReady
                || !ReferenceEquals(planting.ReadyCard, card)
                || hand is null
                || hand.Cards.Count >= CardPile.MaxCardsInHand)
            {
                action.Cancel();
                return;
            }

            var ctx = new GameActionPlayerChoiceContext(action);
            AccessTools.Property(typeof(PlayCardAction), nameof(PlayCardAction.PlayerChoiceContext))
                ?.SetValue(action, ctx);

            if (!await ReadyExtraHand.TryMove(player, field, planting, card, PileType.Hand))
            {
                action.Cancel();
                return;
            }

            Log.Info($"[Cultivate] harvested to hand: {card.Id}");
            await CultivateSystem.CompleteHarvestEffects(ctx, player, card, planting);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ExecuteHarvestToHandAsync failed: {e}");
        }
        finally
        {
            PlayingReadyCards.Remove(card);
            CultivatePileUI.ReleasePendingPlay(planting);
            if (NCardPlayQueue.Instance is { } playQueue && GodotObject.IsInstanceValid(playQueue)
                && playQueue.GetCardNode(card) is { } queuedNode)
            {
                playQueue.RemoveCardFromQueueForExecution(card);
                if (GodotObject.IsInstanceValid(queuedNode) && queuedNode.GetParent() is null)
                    queuedNode.QueueFreeSafely();
            }
            if (player is not null)
                CultivatePileUI.Refresh(player);
        }
    }
}

/// <summary>
/// 收获至手牌借用了 PlayCardAction（TargetId=63）走同步队列，但不属于真正的出牌，
/// 必须阻止它进入 NCardPlayQueue，避免画面中央残留悬停的幽灵卡牌。
/// </summary>
[HarmonyPatch(typeof(NCardPlayQueue))]
public static class HarvestToHandSkipPlayQueuePatch
{
    [HarmonyPrefix]
    [HarmonyPatch("OnActionEnqueued", [typeof(GameAction)])]
    public static bool PrefixOnActionEnqueued(GameAction action)
        => action is not PlayCardAction pca || pca.TargetId != CultivateSystem.HarvestToHandTargetId;

    [HarmonyPrefix]
    [HarmonyPatch("UpdateCardBeforeExecution", [typeof(PlayCardAction)])]
    public static bool PrefixUpdateCardBeforeExecution(PlayCardAction action)
        => action.TargetId != CultivateSystem.HarvestToHandTargetId;

    [HarmonyPrefix]
    [HarmonyPatch("OnLocalCardPlayed")]
    public static bool PrefixOnLocalCardPlayed(PlayCardAction action)
        => action.TargetId != CultivateSystem.HarvestToHandTargetId;
}

/// <summary>
/// 当正在从「第二手牌区」打出待收获牌时，将 NMouseCardPlay 的出牌/取消区域判定
/// 由 ReadyHandUI 区分向上打出、向下收获、拖回取消。
/// </summary>
[HarmonyPatch(typeof(NMouseCardPlay))]
public static class ReadyHandMousePlayZonePatch
{
    private static readonly FieldInfo? LeftMouseDownField =
        AccessTools.Field(typeof(NMouseCardPlay), "_isLeftMouseDown");

    [HarmonyPostfix]
    [HarmonyPatch(nameof(NMouseCardPlay.Start))]
    public static void TrackStart(NMouseCardPlay __instance) => ReadyHandUI.TrackExtraDrag(__instance);

    [HarmonyPrefix]
    [HarmonyPatch("_Input")]
    public static bool PrefixInput(NMouseCardPlay __instance, InputEvent inputEvent)
    {
        if (!ReadyHandUI.IsActivePlay(__instance))
            return true;

        return ReadyHandUI.OnActivePlayInput(__instance, inputEvent);
    }

    [HarmonyPrefix]
    [HarmonyPatch("IsCardInPlayZone")]
    public static bool PrefixIsCardInPlayZone(NMouseCardPlay __instance, ref bool __result)
    {
        if (!ReadyHandUI.IsActivePlay(__instance))
            return true;

        var vp = __instance.GetViewport();
        if (vp is null)
            return true;

        bool isLeftMouseDown = LeftMouseDownField?.GetValue(__instance) is true;
        __result = ReadyHandUI.IsMouseInPlayZone(vp.GetMousePosition(), vp.GetVisibleRect().Size, isLeftMouseDown);
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch("IsCardInCancelZone")]
    public static bool PrefixIsCardInCancelZone(NMouseCardPlay __instance, ref bool __result)
    {
        if (!ReadyHandUI.IsActivePlay(__instance))
            return true;

        var vp = __instance.GetViewport();
        if (vp is null)
            return true;

        __result = ReadyHandUI.IsMouseInCancelZone(vp.GetMousePosition(), vp.GetVisibleRect().Size);
        return false;
    }
}

/// <summary>
/// 拖动待收获牌时阻止重复出牌，进入选牌模式后立即放行选择。
/// </summary>
[HarmonyPatch(typeof(NPlayerHand), "OnHolderPressed")]
public static class ReadyHandBlockNormalHandPatch
{
    [HarmonyPrefix]
    public static bool Prefix(NPlayerHand __instance)
        => __instance.IsInCardSelection || !ReadyHandUI.InCardPlay;
}

/// <summary>
/// 确保待收获牌的悬浮注释始终盖住其他控件显示。
/// </summary>
[HarmonyPatch(typeof(NHoverTipSet), nameof(NHoverTipSet.SetAlignmentForCardHolder), [typeof(NCardHolder)])]
public static class ReadyHandHoverTipZOrderPatch
{
    [HarmonyPostfix]
    public static void Postfix(NHoverTipSet __instance, NCardHolder holder)
    {
        if (!ReadyHandUI.IsReadyHolder(holder))
            return;

        __instance.ZAsRelative = false;
        __instance.ZIndex = 200;
    }
}
