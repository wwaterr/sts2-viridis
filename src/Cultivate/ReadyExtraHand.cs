using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using STS2RitsuLib.CardPiles;
using STS2RitsuLib.CardPiles.Nodes;
using Viridis.Hype;

namespace Viridis.Cultivate;

/// <summary>Pending 管理作物及收获资格，额外手牌堆只装实际产物，不另建映射牌。</summary>
internal static class ReadyExtraHand
{
    private static PileType? _type;
    private static NModExtraHand? _local;
    private static float _appliedRecedeOffset;
    // Optional, read-only hint for the normal fan's neighbour displacement.
    private static readonly FieldInfo? FocusedHolder = AccessTools.Field(typeof(NModExtraHand), "_focusedHolder");
    private static readonly MethodInfo? RemoveHolder = AccessTools.Method(
        typeof(NModExtraHand), "RemoveHolderForPileMove", [typeof(CardModel), typeof(NHandCardHolder)]);
    private static readonly MethodInfo? Payment = typeof(NModExtraHand).Assembly.GetType("STS2RitsuLib.CardPiles.ModExtraHandPlayCoordinator")
        ?.GetMethod("SpendResourcesWithHandSemantics", BindingFlags.NonPublic | BindingFlags.Static);

    internal static void Register()
    {
        if (_type.HasValue)
            return;
        if (RemoveHolder is null || Payment is null || EmptyHandPatch.Query is null)
        {
            Log.Warn("[Cultivate] Extra-hand adapter unavailable. Keeping original ready area.");
            return;
        }

        var definition = ModCardPileRegistry.For(ModEntry.ModId).RegisterOwned("ready_harvest", new ModCardPileSpec
        {
            Scope = ModCardPileScope.CombatOnly,
            Style = ModCardPileUiStyle.ExtraHand,
            Anchor = new ModCardPileAnchor(ModCardPileAnchorKind.ExtraHandAbove, new Vector2(0, -180)),
            CardShouldBeVisible = true,
            ExtraHand = new ModCardPileExtraHandSpec
            {
                // RitsuLib evaluates its built-in transform BEFORE LayoutResolver.
                // Horizontal keeps left/right navigation without indexing the ten-card
                // table for a large harvest. Layout below supplies the actual hand fan.
                Direction = ModExtraHandLayoutDirection.Horizontal,
                ShowPlayableGlow = true,
                AllowCardPlay = true,
                Behaviors = ModExtraHandBehavior.None,
                LayoutResolver = Layout
            },
            VisibleWhen = ctx => ctx.Player is not null && ctx.Pile?.Cards.Count > 0
        });
        _type = definition.PileType;
        Log.Info($"[Cultivate] Ready extra hand enabled: {_type}.");
    }

    internal static void RefreshCardPreviews(Player player)
    {
        if (_local is not { } hand || !GodotObject.IsInstanceValid(hand) || !hand.IsInsideTree())
            return;

        var pending = player.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending;
        if (pending is null)
            return;

        foreach (var planting in pending)
        {
            if (!planting.IsReady || planting.ReadyCard is not { } card)
                continue;

            var holder = hand.GetHolder(card);
            if (holder is null || !GodotObject.IsInstanceValid(holder))
                continue;
            var node = holder.CardNode;
            if (node is not null && GodotObject.IsInstanceValid(node))
                node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            HypeCardPreview.SyncBadge(holder);
        }
    }

    internal static NHandCardHolder? OriginalHolder(CardModel card) =>
        _local is { } hand && GodotObject.IsInstanceValid(hand) && hand.IsInsideTree() ? hand.GetHolder(card) : null;

    // Keep the resting fan tucked under the front row. Only the selected
    // card rises to the original inspection height.
    internal static float RowY(float height, float offsetY, bool focused)
        => height + (focused ? -358f : -165f + Math.Clamp((offsetY + 50f) * 0.55f, -6f, 10f));

    internal static bool IsCrowdedEdge(int index, int count)
        => count >= 5 && (index == 0 || index == count - 1);

    // Even a sparse upper row stays within the scale of a full ten-card hand.
    internal static float RowScale(int index, int count, bool focused, float normalScale)
    {
        if (IsCrowdedEdge(index, count))
            return normalScale * 0.75f;
        return focused ? 0.91f : Math.Min(0.68f, normalScale * 0.84f);
    }

    private static ModExtraHandCardTransform? Layout(ModExtraHandCardContext ctx)
    {
        var hand = ctx.Container;
        if (!ReferenceEquals(_local, hand))
        {
            _local = hand;
            _appliedRecedeOffset = 0f;
            ApplyRecedeOffset(CultivateFanUI.RecedeOffset);
            // Godot routes mouse input by sibling order, independently of ZIndex.
            // The normal hand must own the overlapping part of the resting cards.
            Callable.From(() =>
            {
                if (!GodotObject.IsInstanceValid(hand) || !hand.IsInsideTree())
                    return;
                var parent = hand.GetParent();
                Node? sibling = NPlayerHand.Instance;
                while (sibling is not null && sibling.GetParent() != parent)
                    sibling = sibling.GetParent();
                if (sibling is not null && hand.GetIndex() > sibling.GetIndex())
                    parent.MoveChild(hand, sibling.GetIndex());
            }).CallDeferred();
        }
        CultivateFanUI.MarkReady(ctx.Holder);
        HypeCardPreview.SyncBadge(ctx.Holder);
        var focus = FocusedHolder?.GetValue(hand) as NHandCardHolder;
        var pose = CultivateFanLayout.ForCard(CultivateFanUI.Slots, ctx.Card, ctx.Index, ctx.Count, ctx.IsFocused,
            GodotObject.IsInstanceValid(focus) ? focus!.CardModel : null);
        float baseHandY = hand.Position.Y - _appliedRecedeOffset;
        var origin = new Vector2(hand.Size.X * 0.5f, hand.GetViewportRect().Size.Y - baseHandY);
        return new ModExtraHandCardTransform(origin + pose.Offset, Vector2.One * pose.Scale, pose.Angle, ctx.IsFocused ? 10 : 0);
    }

    internal static void ApplyRecedeOffset(float offset)
    {
        if (_local is not { } hand || !GodotObject.IsInstanceValid(hand) || !hand.IsInsideTree())
            return;

        float delta = offset - _appliedRecedeOffset;
        if (MathF.Abs(delta) < 0.01f)
            return;

        hand.Position = new Vector2(hand.Position.X, hand.Position.Y + delta);
        _appliedRecedeOffset = offset;
    }

    // Planting/wither can change the fan even if no card entered or left RitsuLib.
    internal static void RefreshFan()
    {
        if (_local is { } hand && GodotObject.IsInstanceValid(hand) && hand.IsInsideTree())
            DeferredLayoutPatch.Schedule(hand);
    }

    internal static bool Contains(CardModel? card) => _type is { } type && card?.Pile?.Type == type;

    internal static async Task Enter(IEnumerable<CardModel> cards)
    {
        if (_type is not { } type)
            return;

        var arrivals = cards.Where(c => c.Pile is null && CultivateSystem.IsReadyCard(c)).Distinct().ToList();
        if (arrivals.Count == 0)
            return;

        try
        {
            await CardPileCmd.Add(arrivals, type);
        }
        catch (Exception ex)
        {
            Log.Error($"[Cultivate] Failed to populate extra hand: {ex}");
        }
        // Any unplaced card remains available through the original ready area.
        if (arrivals.Any(c => c.Pile is null && CultivateSystem.IsReadyCard(c)))
            Log.Warn("[Cultivate] Unplaced harvest cards will use the original ready area.");
    }

    // Both harvest destinations use the same claim. If a hook rejects the move
    // or throws before the card leaves, restore the original slot without paying out.
    internal static async Task<bool> TryMove(Player player, FusionCultivateFieldPower field, Planting planting,
        CardModel card, PileType destination)
    {
        var index = field.Pending.IndexOf(planting);
        if (index < 0 || !planting.IsReady || !ReferenceEquals(planting.ReadyCard, card)
            || (card.Pile is not null && !Contains(card)))
            return false;
        field.Pending.RemoveAt(index);
        try
        {
            if (player.Creature?.CombatState?.ContainsCard(card) == true)
                await CardPileCmd.Add(card, destination);
            else
                await CardPileCmd.AddGeneratedCardToCombat(card, destination, player);
        }
        catch (Exception ex)
        {
            Log.Error($"[Cultivate] Moving {card.Id} to {destination} failed: {ex}");
        }
        // The actual pile matters even if a downstream effect threw after moving it.
        if (card.Pile is not null && !Contains(card))
            return true;
        if (!field.Pending.Contains(planting))
            field.Pending.Insert(Math.Min(index, field.Pending.Count), planting);
        Log.Warn($"[Cultivate] {card.Id} stayed ready after a rejected move to {destination}.");
        return false;
    }

    internal static Task<(int, int)> Spend(CardModel card) => Contains(card) && Payment is not null
        ? (Task<(int, int)>)Payment.Invoke(null, [card])!
        : card.SpendResources();

    // Replant and wither have no destination pile. RitsuLib normally releases the
    // holder when moving to another pile, so release it explicitly on these paths.
    internal static async Task Retire(Planting planting)
    {
        if (planting.ReadyCard is not { } card || !Contains(card))
            return;

        try
        {
            if (_local is { } hand && GodotObject.IsInstanceValid(hand) && hand.IsInsideTree()
                && hand.GetHolder(card) is { } holder && GodotObject.IsInstanceValid(holder))
            {
                if (ReadyHandUI.IsDragging(card))
                    ReadyHandUI.CancelActivePlay();
                var node = holder.CardNode;
                RemoveHolder!.Invoke(hand, [card, holder]);
                if (node is not null && GodotObject.IsInstanceValid(node) && node.GetParent() is null)
                    node.QueueFreeSafely();
            }
        }
        catch (Exception ex)
        {
            // A UI node can be released while a player choice is open.
            // Never leave a playable card behind after its planting is gone.
            Log.Warn($"[Cultivate] Releasing extra-hand holder for {card.Id} failed: {ex}");
        }
        await CardPileCmd.RemoveFromCombat(card, skipVisuals: true);
    }

    internal static void Reset()
    {
        _local = null;
        _appliedRecedeOffset = 0f;
        DeferredLayoutPatch.Pending = null;
    }

    // Reparenting a focused card emits Unfocused while Godot still locks the
    // old parent's children. Let that move finish before reordering this fan.
    [HarmonyPatch]
    private static class DeferredLayoutPatch
    {
        private static readonly MethodInfo? Arrange = AccessTools.DeclaredMethod(
            typeof(NModExtraHand), "ArrangeCards", Type.EmptyTypes);
        internal static NModExtraHand? Pending;
        private static bool _flushing;
        private static bool Prepare() => Arrange is not null;
        private static MethodBase TargetMethod() => Arrange!;

        private static bool Prefix(NModExtraHand __instance)
        {
            if (!ReferenceEquals(__instance, _local) || _flushing)
                return true;
            Schedule(__instance);
            return false;
        }

        internal static void Schedule(NModExtraHand hand)
        {
            if (Arrange is null || ReferenceEquals(Pending, hand))
                return;
            Pending = hand;
            Callable.From(() => Flush(hand)).CallDeferred();
        }

        private static void Flush(NModExtraHand hand)
        {
            if (!ReferenceEquals(Pending, hand))
                return;
            Pending = null;
            if (!ReferenceEquals(hand, _local) || !GodotObject.IsInstanceValid(hand)
                || !hand.IsInsideTree() || hand.IsQueuedForDeletion())
                return;
            _flushing = true;
            try
            {
                Arrange!.Invoke(hand, null);
            }
            finally
            {
                _flushing = false;
            }
        }
    }

    // RitsuLib uses a temporary combined hand for CheckForEmptyHand. Preserve
    // other mods' extra hands and the separate "can still play" UI checks.
    [HarmonyPatch]
    private static class EmptyHandPatch
    {
        internal static readonly MethodInfo? Query = typeof(NModExtraHand).Assembly.GetType("STS2RitsuLib.CardPiles.ModExtraHandHandView")
            ?.GetMethod("GetForQueries", BindingFlags.Static | BindingFlags.NonPublic);
        private static bool Prepare() => Query is not null;
        private static MethodBase TargetMethod() => Query!;
        private static void Postfix(PileType __0, Player __1, ref CardPile __result)
        {
            if (__0 != PileType.Hand || !_type.HasValue || __1.PlayerCombatState?.Hand is not { } hand
                || hand.Cards.Count != 0 || ReferenceEquals(__result, hand) || __result.Cards.Count == 0)
                return;
            if (__result.Cards.All(Contains))
                __result = hand;
        }
    }
}
