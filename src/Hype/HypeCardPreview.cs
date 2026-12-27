using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Viridis.Cards;
using Viridis.Config;
using Viridis.Cultivate;
using Viridis.Powers;

namespace Viridis.Hype;

internal enum PolarityBadgeKind
{
    None,
    Block,
    Vigor
}

/// <summary>
/// Refreshes visible hand and ready-queue card text and top-edge polarity
/// badges after Kaozi/Anti-Stomp polarity or dependent state changes.
/// </summary>
internal static class HypeCardPreview
{
    private const string BadgeNodeName = "ViridisPolarityBadge";
    private static readonly Vector2 BadgeSize = new(48f, 48f);
    // Centered on the top edge (y = -211) of the 300x422 card face inside NHandCardHolder.
    private static readonly Vector2 BadgePosition = new(-24f, -235f);

    private static Player? _lastPlayer;
    private static int _lastKaozi;
    private static int _lastAnti;
    private static bool _lastEssentialFlirting;
    private static bool _lastHasNailong;
    private static bool _lastHasLikeYou;
    private static bool _lastHasEnergy;
    private static bool _lastHasViewers;
    private static bool _lastFullHypeMode;
    private static bool _hasLast;

    private static Texture2D? _blockIcon;
    private static Texture2D? _vigorIcon;
    private static bool _blockIconTried;
    private static bool _vigorIconTried;

    internal static void RefreshIfPolarityChanged(Player? player)
    {
        if (player is null)
            return;

        int kaozi = HypeSystem.KaoziStacks(player);
        int anti = HypeSystem.AntiStompStacks(player);
        var creature = player.Creature;
        bool essentialFlirting = creature?.GetPower<FusionEssentialFlirtingPower>() is not null;
        bool hasNailong = creature?.GetPower<FusionNailongVoiceChangerPower>() is { Amount: > 0 };
        bool hasLikeYou = creature?.GetPower<FusionLikeYouPower>() is { Amount: > 0 };
        bool hasEnergy = (player.PlayerCombatState?.Energy ?? 0) > 0;
        bool hasViewers = HypeSystem.GetAmount(player) > 0;
        bool fullHypeMode = ViridisSettings.IsFullHypeMode;

        if (_hasLast
            && ReferenceEquals(player, _lastPlayer)
            && kaozi == _lastKaozi
            && anti == _lastAnti
            && essentialFlirting == _lastEssentialFlirting
            && hasNailong == _lastHasNailong
            && hasLikeYou == _lastHasLikeYou
            && hasEnergy == _lastHasEnergy
            && hasViewers == _lastHasViewers
            && fullHypeMode == _lastFullHypeMode)
            return;

        _hasLast = true;
        _lastPlayer = player;
        _lastKaozi = kaozi;
        _lastAnti = anti;
        _lastEssentialFlirting = essentialFlirting;
        _lastHasNailong = hasNailong;
        _lastHasLikeYou = hasLikeYou;
        _lastHasEnergy = hasEnergy;
        _lastHasViewers = hasViewers;
        _lastFullHypeMode = fullHypeMode;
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
        _lastHasNailong = false;
        _lastHasLikeYou = false;
        _lastHasEnergy = false;
        _lastHasViewers = false;
        _lastFullHypeMode = false;
    }

    internal static PolarityBadgeKind ResolveBadge(CardModel? card)
    {
        if (!ViridisSettings.IsFullHypeMode)
            return PolarityBadgeKind.None;

        if (card?.Owner is not { } player || player.Creature is not { } creature)
            return PolarityBadgeKind.None;

        if (creature.GetPower<FusionEssentialFlirtingPower>() is not null)
            return PolarityBadgeKind.None;

        int kaozi = HypeSystem.KaoziStacks(player);
        int anti = HypeSystem.AntiStompStacks(player);

        if (kaozi > 0 && anti == 0)
        {
            if (WillGainAntiStompOnPlay(card, player, creature))
                return PolarityBadgeKind.Block;
            return PolarityBadgeKind.None;
        }

        if (anti > 0 && kaozi == 0)
        {
            if (WillGainKaoziOnPlay(card, player, creature))
                return PolarityBadgeKind.Vigor;
            return PolarityBadgeKind.None;
        }

        return PolarityBadgeKind.None;
    }

    private static bool WillGainAntiStompOnPlay(CardModel card, Player player, MegaCrit.Sts2.Core.Entities.Creatures.Creature creature)
    {
        if (card.Type != CardType.Power)
        {
            foreach (var v in card.DynamicVars.Values)
            {
                if (v is AntiStompGainVar or AntiStompGainIntVar && v.BaseValue > 0m)
                    return true;
            }
        }

        if (card is HiddenTrail && (player.PlayerCombatState?.Energy ?? 0) > 0)
            return true;

        if (card is BadEnd && HypeSystem.GetAmount(player) > 0)
            return true;

        if (card is NailongVoiceChanger)
            return true;

        if (card is HeavenlyMelody && creature.GetPower<FusionNailongVoiceChangerPower>() is not null)
            return true;

        return false;
    }

    private static bool WillGainKaoziOnPlay(CardModel card, Player player, MegaCrit.Sts2.Core.Entities.Creatures.Creature creature)
    {
        if (card.Type != CardType.Power)
        {
            foreach (var v in card.DynamicVars.Values)
            {
                if (v is KaoziGainVar or KaoziGainIntVar && v.BaseValue > 0m)
                    return true;
            }
        }

        if (card is HeavenlyMelody && creature.GetPower<FusionNailongVoiceChangerPower>() is not null)
            return false;

        if (card is Llbbhhb && HypeSystem.GetAmount(player) > 0)
            return true;

        if (creature.GetPower<FusionLikeYouPower>() is { Amount: > 0 } && card is Joy)
            return true;

        return false;
    }

    internal static void SyncHandBadges(NPlayerHand? handNode)
    {
        if (handNode is null || !GodotObject.IsInstanceValid(handNode))
            return;

        foreach (var holder in handNode.ActiveHolders)
            SyncBadge(holder);
    }

    // Attach to the disposable NHandCardHolder (never to its pooled NCard) so the
    // badge stays on the exact same Z layer as its card and never leaks across piles.
    internal static void SyncBadge(NHandCardHolder? holder)
    {
        if (holder is null || !GodotObject.IsInstanceValid(holder))
            return;

        var kind = ResolveBadge(holder.CardModel);
        var existing = holder.GetNodeOrNull<TextureRect>(BadgeNodeName);
        if (kind == PolarityBadgeKind.None)
        {
            if (existing is not null && GodotObject.IsInstanceValid(existing))
                existing.Visible = false;
            return;
        }

        var icon = GetIcon(kind);
        if (icon is null)
        {
            if (existing is not null && GodotObject.IsInstanceValid(existing))
                existing.Visible = false;
            return;
        }

        if (existing is null || !GodotObject.IsInstanceValid(existing))
        {
            existing = new TextureRect
            {
                Name = BadgeNodeName,
                Position = BadgePosition,
                Size = BadgeSize,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                ZAsRelative = true,
                ZIndex = 0
            };
            holder.AddChild(existing);
        }

        existing.Texture = icon;
        existing.Visible = true;
    }

    private static Texture2D? GetIcon(PolarityBadgeKind kind)
    {
        if (kind == PolarityBadgeKind.Block)
        {
            if (!_blockIconTried)
            {
                _blockIconTried = true;
                try
                {
                    _blockIcon = ResourceLoader.Load<Texture2D>("res://images/ui/combat/block.png");
                    if (_blockIcon is null && HoverTipFactory.Static(StaticHoverTip.Block) is HoverTip tip)
                        _blockIcon = tip.Icon;
                }
                catch (Exception ex)
                {
                    Log.Warn($"[Hype] Failed to load Block badge icon: {ex.Message}");
                }
            }
            return _blockIcon;
        }

        if (kind == PolarityBadgeKind.Vigor)
        {
            if (!_vigorIconTried)
            {
                _vigorIconTried = true;
                try
                {
                    _vigorIcon = ModelDb.Power<VigorPower>().Icon;
                }
                catch (Exception ex)
                {
                    Log.Warn($"[Hype] Failed to load Vigor badge icon: {ex.Message}");
                }
            }
            return _vigorIcon;
        }

        return null;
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
            SyncHandBadges(handNode);
        }

        ReadyExtraHand.RefreshCardPreviews(player);
        ReadyHandUI.RefreshCardPreviews();
    }
}
