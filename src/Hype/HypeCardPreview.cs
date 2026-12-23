using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Viridis.Cards;
using Viridis.Cultivate;

namespace Viridis.Hype;

/// <summary>
/// Refreshes visible hand and ready-queue card text after Kaozi/Anti-Stomp
/// polarity changes. Card preview values themselves are computed by
/// HypeGainVars; this only makes the current values appear immediately instead
/// of waiting for a later redraw.
/// </summary>
internal static class HypeCardPreview
{
    private static Player? _lastPlayer;
    private static int _lastKaozi;
    private static int _lastAnti;
    private static bool _lastEssentialFlirting;
    private static bool _hasLast;

    internal static void RefreshIfPolarityChanged(Player? player)
    {
        if (player is null)
            return;

        int kaozi = HypeSystem.KaoziStacks(player);
        int anti = HypeSystem.AntiStompStacks(player);
        bool essentialFlirting = player.Creature?.GetPower<FusionEssentialFlirtingPower>() is not null;
        if (_hasLast && ReferenceEquals(player, _lastPlayer) && kaozi == _lastKaozi && anti == _lastAnti
            && essentialFlirting == _lastEssentialFlirting)
            return;

        _hasLast = true;
        _lastPlayer = player;
        _lastKaozi = kaozi;
        _lastAnti = anti;
        _lastEssentialFlirting = essentialFlirting;
        RefreshCards(player);
    }

    internal static void RefreshNow(Player? player)
    {
        if (player is not null)
            RefreshCards(player);
    }

    internal static void Reset()
    {
        _hasLast = false;
        _lastPlayer = null;
        _lastKaozi = 0;
        _lastAnti = 0;
        _lastEssentialFlirting = false;
    }

    private static void RefreshCards(Player player)
    {
        var hand = player.PlayerCombatState?.Hand;
        var handNode = NPlayerHand.Instance;
        if (hand is not null && handNode is not null && GodotObject.IsInstanceValid(handNode))
        {
            foreach (var card in hand.Cards)
            {
                var node = handNode.GetCard(card);
                if (node is not null && GodotObject.IsInstanceValid(node))
                    node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            }
        }

        ReadyExtraHand.RefreshCardPreviews(player);
        ReadyHandUI.RefreshCardPreviews();
    }
}
