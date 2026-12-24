using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Runs;

namespace Viridis.Cultivate;

/// <summary>栽培手牌时让原版选牌界面同时显示待收获牌。只借用显示节点，不移动牌堆。</summary>
internal static class CultivateHandSelection
{
    private static NPlayerHand? _hand;
    private static List<CardModel> _ready = [];
    private static Dictionary<CardModel, CardModel>? _originals;

    // HoveredModelData also needs a registered combat card, even in solo runs.
    internal static CardModel OriginalOf(CardModel card) => _originals?.GetValueOrDefault(card) ?? card;

    // Keep the previous hand-then-ready index protocol for network and replay.
    // FromHand alone filters by the real hand pile and skips an empty hand.
    internal static async Task<IReadOnlyList<CardModel>> Choose(PlayerChoiceContext ctx, Player player,
        AbstractModel source, CardSelectorPrefs prefs, IReadOnlyList<CardModel> normal, IReadOnlyList<CardModel> ready)
    {
        if (CombatManager.Instance.IsOverOrEnding || player.Creature.IsDead)
            return [];
        if (CombatManager.Instance.IsPlayerReadyToEndTurn(player) && player.Creature.CombatState?.CurrentSide == CombatSide.Player)
            CombatManager.Instance.TryUndoReadyToEndTurn(player);

        var cards = normal.Concat(ready).ToList();
        var run = RunManager.Instance;
        var selector = run.CardSelectorStack.GetSelector(player);
        bool automatic = !prefs.RequireManualConfirmation && cards.Count <= prefs.MinSelect;
        if (selector is not null)
            return automatic ? cards : (await selector.GetSelectedCards(cards, prefs.MinSelect, prefs.MaxSelect)).ToList();

        var sync = run.PlayerChoiceSynchronizer;
        var id = sync.ReserveChoiceId(player);
        await ctx.SignalPlayerChoiceBegun(player, PlayerChoiceOptions.None);
        try
        {
            if (automatic)
                return cards;
            if (!LocalContext.IsMe(player) || run.NetService.Type == NetGameType.Replay)
            {
                var indexes = (await sync.WaitForRemoteChoice(player, id)).AsIndexes();
                return indexes.Select(i => cards[i]).ToList();
            }
            if (run.CardSelectorStack.LocalSelector is { } local)
                return (await local.GetSelectedCards(cards, prefs.MinSelect, prefs.MaxSelect)).ToList();

            var selected = await SelectLocal(source, prefs, normal, ready);
            sync.SyncLocalChoice(player, id, PlayerChoiceResult.FromIndexes(selected.Select(c => cards.IndexOf(c)).ToList()));
            return selected;
        }
        finally
        {
            await ctx.SignalPlayerChoiceEnded();
        }
    }

    private static async Task<List<CardModel>> SelectLocal(AbstractModel source, CardSelectorPrefs prefs,
        IReadOnlyList<CardModel> normal, IReadOnlyList<CardModel> ready)
    {
        var hand = NPlayerHand.Instance;
        if (hand is null || !hand.IsInsideTree())
            return [];
        hand.CancelAllCardPlay();
        ReadyHandUI.CancelActivePlay();
        // RitsuLib reroutes Add (also called on deselection) by model.Pile.
        // A hidden original is still registered in the extra hand. Use detached
        // previews only locally, and map them back by instance, never by card ID.
        var originals = new Dictionary<CardModel, CardModel>(ReferenceEqualityComparer.Instance);
        var previews = new List<CardModel>(ready.Count);
        foreach (var card in ready)
        {
            var preview = (CardModel)card.MutableClone();
            originals.Add(preview, card);
            previews.Add(preview);
        }
        _originals = originals;
        _ready = previews;
        _hand = hand;
        var hidden = new List<Control>();
        try
        {
            for (int i = previews.Count - 1; i >= 0; i--)
            {
                if (ReadyHandUI.OriginalHolder(ready[i]) is { Visible: true } original)
                {
                    hidden.Add(original);
                    original.Visible = false;
                }
                var node = NCard.Create(previews[i]);
                if (node is null)
                    return [];
                var holder = hand.Add(node, 0);
                holder.Position = holder.TargetPosition;
                holder.InSelectMode = true;
            }
            bool Eligible(CardModel c) => originals.TryGetValue(c, out var original)
                ? CultivateSystem.IsReadyCard(original)
                : normal.Contains(c) && ReferenceEquals(c.Pile, c.Owner.PlayerCombatState?.Hand);
            var selected = await hand.SelectCards(prefs, Eligible, source);
            return selected.Select(OriginalOf).ToList();
        }
        finally
        {
            try
            {
                // Selected holders are also returned by GetCardHolder. Remove both
                // kinds before the source finishes and restores cards to the hand.
                if (GodotObject.IsInstanceValid(hand) && hand.IsInsideTree())
                    foreach (var preview in previews)
                    {
                        if (hand.GetCardHolder(preview) is not { } holder)
                            continue;
                        var node = holder.CardNode;
                        hand.RemoveCardHolder(holder);
                        if (node is not null && GodotObject.IsInstanceValid(node) && node.GetParent() is null)
                            node.QueueFreeSafely();
                    }
            }
            finally
            {
                _hand = null;
                _originals = null;
                _ready = [];
                foreach (var original in hidden)
                    if (GodotObject.IsInstanceValid(original))
                        original.Visible = true;
            }
        }
    }

    // Vanilla StartCardPlay sets the other hitboxes to Ignore while dragging.
    // Our two-row layout replaces the refresh that normally re-enables them.
    private static void RestoreSelectionInput(NPlayerHand hand, IReadOnlyList<NHandCardHolder> holders)
    {
        if (!hand.IsInCardSelection)
            return;
        foreach (var holder in holders)
            if (holder.Hitbox.MouseFilter == Control.MouseFilterEnum.Ignore)
                holder.Hitbox.MouseFilter = Control.MouseFilterEnum.Stop;
    }

    // Keep two fans. Passing the combined count to the vanilla layout can
    // exceed its ten-position table even when both individual rows fit.
    [HarmonyPatch(typeof(NPlayerHand), "RefreshLayout")]
    private static class LayoutPatch
    {
        private static bool Prefix(NPlayerHand __instance)
        {
            if (!ReferenceEquals(__instance, _hand))
                return true;
            var all = __instance.ActiveHolders;
            var upper = all.Where(h => h.CardModel is { } c && _ready.Contains(c))
                .OrderBy(h => _ready.IndexOf(h.CardModel!)).ToList();
            if (upper.Count == 0)
                return true;
            RestoreSelectionInput(__instance, all);
            var lower = all.Except(upper).ToList();
            // DeselectCard re-adds a ready card at the end of the hand.
            // Keep normal cards on top in the overlapping area after undo.
            for (int i = 0; i < upper.Count; i++)
                if (upper[i].GetIndex() != i)
                    __instance.CardHolderContainer.MoveChild(upper[i], i);
            Arrange(__instance, upper, true);
            Arrange(__instance, lower, false);
            return false;
        }

        private static void Arrange(NPlayerHand hand, List<NHandCardHolder> row, bool upper)
        {
            int count = row.Count;
            int focus = row.FindIndex(h => h == hand.FocusedHolder);
            for (int i = 0; i < count; i++)
            {
                var holder = row[i];
                bool focused = focus == i;
                Vector2 pos, scale;
                float angle;
                if (upper)
                {
                    // The preview maps back to the same slot as its hidden original.
                    // Locked artwork has no holder and never participates in selection.
                    CultivateFanUI.MarkReady(holder);
                    var pose = CultivateFanLayout.ForCard(CultivateFanUI.Slots, OriginalOf(holder.CardModel!),
                        i, count, focused, focus < 0 ? null : OriginalOf(row[focus].CardModel!));
                    pos = pose.Offset;
                    angle = pose.Angle;
                    scale = Vector2.One * pose.Scale;
                }
                else
                {
                    pos = HandPosHelper.GetPosition(count, i);
                    if (focus >= 0)
                        pos.X += Math.Sign(i - focus) * Math.Max(0, 100 - 25 * Math.Abs(i - focus));
                    scale = HandPosHelper.GetScale(count);
                    angle = HandPosHelper.GetAngle(count, i);
                    if (focused)
                        pos.Y = -holder.Hitbox.Size.Y * 0.5f + 2f;
                }
                if (focused)
                {
                    holder.SetScaleInstantly(upper ? scale : Vector2.One);
                    holder.SetAngleInstantly(0f);
                }
                else
                {
                    holder.SetTargetAngle(angle);
                    holder.SetTargetScale(scale);
                }
                holder.SetTargetPosition(pos);
                holder.SetIndexLabel(upper ? 0 : i + 1);
                holder.FocusNeighborLeft = row[(i + count - 1) % count].GetPath();
                holder.FocusNeighborRight = row[(i + 1) % count].GetPath();
            }
        }
    }
}
