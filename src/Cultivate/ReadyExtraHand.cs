using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Helpers;
using STS2RitsuLib.CardPiles;
using STS2RitsuLib.CardPiles.Nodes;
using Viridis.Hype;

namespace Viridis.Cultivate;

/// <summary>Pending 管理作物及收获资格，额外手牌堆只装实际产物，不另建映射牌。</summary>
internal static class ReadyExtraHand
{
    private static PileType? _type;
    private static NModExtraHand? _local;
    private static float _restY;
    private static readonly MethodInfo? RemoveHolder = AccessTools.Method(
        typeof(NModExtraHand), "RemoveHolderForPileMove", [typeof(CardModel), typeof(NHandCardHolder)]);
    private static readonly MethodInfo? Payment = typeof(NModExtraHand).Assembly.GetType("STS2RitsuLib.CardPiles.ModExtraHandPlayCoordinator")
        ?.GetMethod("SpendResourcesWithHandSemantics", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly FieldInfo? FocusedHolderField = AccessTools.Field(typeof(NModExtraHand), "_focusedHolder");
    private static readonly FieldInfo? CardLayerField = AccessTools.Field(typeof(NModExtraHand), "_cardLayer");
    private static readonly MethodInfo? ArrangeCardsMethod = AccessTools.Method(typeof(NModExtraHand), "ArrangeCards");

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
                Direction = ModExtraHandLayoutDirection.VanillaHand,
                // The shared fan handles turn-end and hover as a single movement.
                // Keep the framework's disabled tint and input handling, without its second slide.
                DisabledOffset = Vector2.Zero,
                ShowPlayableGlow = true,
                AllowCardPlay = true,
                Behaviors = ModExtraHandBehavior.None,
                LayoutResolver = Layout
            },
            // Growing crops are previews in the same row, so keep the row alive
            // even when there is no ready card to mount yet.
            VisibleWhen = ctx => ctx.Player is not null
                && (ctx.Pile?.Cards.Count > 0
                    || ctx.Player.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending.Count > 0)
        });
        _type = definition.PileType;
        Log.Info($"[Cultivate] Ready extra hand enabled: {_type}.");
    }

    internal static NHandCardHolder? OriginalHolder(CardModel card) =>
        _local is { } hand && GodotObject.IsInstanceValid(hand) && hand.IsInsideTree() ? hand.GetHolder(card) : null;

    // Track the bottom edge like the normal hand. Keep even the outer
    // cards' centres above the resting hand and lift focused cards clear.
    internal static float RowY(float height, float offsetY, bool focused)
        => height - 232f + (focused ? -126f : (offsetY + 50f) * 0.72f);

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
            BindLocal(hand);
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
        var focused = FocusedHolderField?.GetValue(hand) as NHandCardHolder;
        var fan = CultivateFanLayout.ForCard(
            CultivateFanUI.Slots,
            ctx.Card,
            ctx.Index,
            ctx.Count,
            ctx.IsFocused,
            focused is not null && GodotObject.IsInstanceValid(focused) ? focused.CardModel : null);
        return new ModExtraHandCardTransform(
            new Vector2(hand.Size.X * 0.5f, hand.GetViewportRect().Size.Y - _restY) + fan.Offset,
            Vector2.One * fan.Scale,
            fan.Angle,
            ctx.IsFocused ? 10 : 0);
    }

    // Growing crops and ready cards share one row. These helpers translate a
    // pending-queue position into the RitsuLib extra-hand container's layout.
    private static int CombinedIndexOf(Player? player, CardModel? card, out int count)
    {
        count = 0;
        var pending = player?.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending;
        if (pending is null)
            return -1;

        int found = -1;
        foreach (var p in pending)
        {
            if (p.IsReady && p.ReadyCard is null)
                continue;
            if (p.IsReady && ReferenceEquals(p.ReadyCard, card))
                found = count;
            count++;
        }
        return found;
    }

    private static int FocusedRowIndex(NModExtraHand hand, Player? player)
    {
        if (FocusedHolderField?.GetValue(hand) is not NHandCardHolder holder)
            return -1;
        return CombinedIndexOf(player, holder.CardModel, out _);
    }

    private static (Vector2 Position, Vector2 Scale, float Rotation) ComputeRow(
        NModExtraHand hand, int index, int count, bool focused, int focusedIndex)
    {
        var size = hand.GetViewportRect().Size;
        var position = HandPosHelper.GetPosition(count, index);
        if (focusedIndex >= 0)
        {
            float distance = Mathf.Abs(focusedIndex - index);
            float displacement = Mathf.Lerp(100f, 0f, Mathf.Min(1f, distance / 4f));
            position += Vector2.Left * Mathf.Sign(focusedIndex - index) * displacement;
        }
        // HandPosHelper returns the fan offset from the hand centre; the native
        // layout adds the container half-size. Keep that same convention here so
        // combined rows line up with the unmodified extra-hand rows.
        var local = new Vector2(hand.Size.X * 0.5f + position.X * 0.76f,
            RowY(size.Y, position.Y, focused) - _restY);
        var scale = Vector2.One * RowScale(index, count, focused, HandPosHelper.GetScale(count).X);
        float rotation = (focused ? 0f : HandPosHelper.GetAngle(count, index)) * 0.7f;
        return (local, scale, rotation);
    }

    internal static NModExtraHand? Local
    {
        get
        {
            if (_local is { } existing && GodotObject.IsInstanceValid(existing) && existing.IsInsideTree())
                return existing;
            BindLocal(null);
            if (!_type.HasValue)
                return null;
            var tree = NPlayerHand.Instance?.GetTree();
            if (tree is null)
                return null;
            foreach (var node in tree.Root.FindChildren("*", "", true, false))
            {
                if (node is NModExtraHand hand && hand.Definition.PileType == _type)
                {
                    BindLocal(hand);
                    return hand;
                }
            }
            return null;
        }
    }

    internal static Control? CardLayer =>
        Local is { } hand && CardLayerField?.GetValue(hand) is Control layer ? layer : null;

    internal static void RefreshLayout()
    {
        if (ArrangeCardsMethod is null || Local is not { } hand)
            return;
        try
        {
            ArrangeCardsMethod.Invoke(hand, null);
        }
        catch (Exception e)
        {
            Log.Warn($"[Cultivate] Extra-hand relayout failed: {e.Message}");
        }
    }

    private static void BindLocal(NModExtraHand? hand)
    {
        if (ReferenceEquals(_local, hand)) return;
        // Restore the anchor even if the previous hand was temporarily detached.
        ApplyRecedeOffset(0f);
        _local = hand;
        _restY = hand?.Position.Y ?? 0f;
        ApplyRecedeOffset(CultivateFanUI.RecedeOffset);
    }

    internal static void ApplyRecedeOffset(float offset)
    {
        if (_local is not { } hand || !GodotObject.IsInstanceValid(hand) || hand.IsQueuedForDeletion())
            return;

        float y = _restY + offset;
        if (MathF.Abs(hand.Position.Y - y) > 0.001f)
            hand.Position = new Vector2(hand.Position.X, y);
    }

    internal static void RefreshFan()
    {
        if (_local is { } hand && GodotObject.IsInstanceValid(hand) && hand.IsInsideTree())
            DeferredLayoutPatch.Schedule(hand);
    }

    internal static (Vector2 Position, Vector2 Scale, float Rotation) RowTransform(Player player, int index, int count)
    {
        if (Local is not { } hand || count <= 0)
            return (Vector2.Zero, Vector2.One, 0f);

        index = Math.Clamp(index, 0, count - 1);
        int focusedIndex = FocusedRowIndex(hand, player);
        var row = ComputeRow(hand, index, count, focused: false, focusedIndex);
        return (row.Position, row.Scale, row.Rotation);
    }

    /// <summary>Global-space version used when the preview layer lives in ReadyHandUI's overlay.</summary>
    internal static (Vector2 Position, Vector2 Scale, float Rotation) RowGlobalTransform(Player player, int index, int count)
    {
        if (Local is { } hand)
        {
            var row = RowTransform(player, index, count);
            return (hand.GlobalPosition + row.Position, row.Scale, row.Rotation);
        }

        if (count <= 0)
            return (Vector2.Zero, Vector2.One, 0f);
        index = Math.Clamp(index, 0, count - 1);
        var size = NPlayerHand.Instance?.GetViewportRect().Size ?? new Vector2(1920f, 1080f);
        var fan = HandPosHelper.GetPosition(count, index);
        var position = new Vector2(size.X * 0.5f + fan.X * 0.76f, RowY(size.Y, fan.Y, false));
        float scale = RowScale(index, count, false, HandPosHelper.GetScale(count).X);
        float rotation = HandPosHelper.GetAngle(count, index) * 0.7f;
        return (position, new Vector2(scale, scale), rotation);
    }

    internal static void RefreshCardPreviews(Player player)
    {
        if (Local is not { } hand)
            return;

        var pending = player.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending;
        if (pending is null)
            return;

        foreach (var planting in pending)
        {
            if (!planting.IsReady || planting.ReadyCard is not { } card)
                continue;

            var node = hand.GetCard(card);
            if (node is not null && GodotObject.IsInstanceValid(node))
                node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            HypeCardPreview.SyncBadge(hand.GetHolder(card));
        }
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
        BindLocal(null);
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

        internal static void Schedule(NModExtraHand hand)
        {
            if (Arrange is not null && !ReferenceEquals(Pending, hand))
            {
                Pending = hand;
                Callable.From(() => Flush(hand)).CallDeferred();
            }
        }

        private static bool Prefix(NModExtraHand __instance)
        {
            if (!ReferenceEquals(__instance, _local) || _flushing)
                return true;
            Schedule(__instance);
            return false;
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
