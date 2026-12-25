using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Cards;
using Viridis.Hype;

namespace Viridis.Powers;

/// <summary>隐藏辅助能力：下回合开始时，在手牌中加入一张《忘记浇水！》。</summary>
public sealed class FusionBigSleepNextTurnPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    protected override bool IsVisibleInternal => false;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        int count = Math.Max(0, Amount);
        await PowerCmd.Remove(this);

        var combat = player.Creature?.CombatState;
        if (combat is null)
            return;

        for (int i = 0; i < count; i++)
        {
            try
            {
                var forgot = combat.CreateCard<ForgotToWater>(player);
                await CardPileCmd.AddGeneratedCardToCombat(forgot, PileType.Hand, player);
            }
            catch (Exception e)
            {
                Log.Error($"[BigSleep] add ForgotToWater failed: {e}");
            }
        }
    }
}

/// <summary>随机掉落：每回合开始将厕纸加入手牌，打出厕纸时按提供的反踩获得活力。</summary>
public sealed class FusionRandomDropPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public int UpgradedStacks { get; set; }

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/random_drop.ctex", "res://Viridis/images/powers/random_drop.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_RANDOM_DROP_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_RANDOM_DROP_POWER.description");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        var combat = player.Creature?.CombatState;
        int total = Math.Max(0, Amount);
        if (combat is null || total <= 0)
            return;

        int upgraded = Math.Clamp(UpgradedStacks, 0, total);
        for (int i = 0; i < total; i++)
        {
            try
            {
                var toiletPaper = combat.CreateCard<ToiletPaper>(player);
                if (i < upgraded)
                    CardCmd.Upgrade(toiletPaper, CardPreviewStyle.None);
                await CardPileCmd.AddGeneratedCardToCombat(toiletPaper, PileType.Hand, player);
            }
            catch (Exception e)
            {
                Log.Error($"[RandomDrop] add ToiletPaper failed: {e}");
            }
        }
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Player != Owner.Player || play.Card is not ToiletPaper)
            return;

        int antiProvided = (int)play.Card.DynamicVars["FusionAntiStompPower"].BaseValue;
        int totalVigor = antiProvided * Math.Max(1, Amount);
        if (totalVigor > 0)
            await PowerCmd.Apply<VigorPower>(ctx, Owner, totalVigor, Owner, null);
    }
}

/// <summary>奶龙变声器：唱/歌牌额外获得反踩；提供反踩的牌减费并在打出时造成同接伤害。</summary>
public sealed class FusionNailongVoiceChangerPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/nailong_voice_changer.ctex", "res://Viridis/images/powers/nailong_voice_changer.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_NAILONG_VOICE_CHANGER_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_NAILONG_VOICE_CHANGER_POWER.description");

    public override async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Player != Owner.Player)
            return;

        if (NailongVoiceChangerRules.IsZeroCostCard(play.Card))
            await HypeSystem.GainAntiStomp(ctx, play.Player, Amount, play.Card);

        if (!NailongVoiceChangerRules.ProvidesAntiStomp(play.Card))
            return;

        int viewers = HypeSystem.GetAmount(play.Player);
        if (viewers <= 0)
            return;

        if (play.Player.Creature?.CombatState is not { } combat || combat.HittableEnemies.Count == 0)
            return;

        // Mirror Mercury Hourglass: unpowered damage with the player as the
        // dealer but no card source. This must not consume Vigor.
        // The card text promises a single random enemy, not every enemy.
        var target = play.Player.RunState.Rng.CombatTargets.NextItem(combat.HittableEnemies);
        if (target is null)
            return;
        await CreatureCmd.Damage(ctx, new[] { target }, viewers, ValueProp.Unpowered, Owner);
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        if (card.Owner == Owner.Player
            && NailongVoiceChangerRules.ProvidesAntiStomp(card)
            && originalCost > 0m
            && !card.EnergyCost.CostsX)
        {
            modifiedCost = Math.Max(0m, originalCost - 1m);
            return true;
        }

        modifiedCost = originalCost;
        return false;
    }
}

/// <summary>二球悬铃木：提高低稀有度卡牌的格挡与对敌方伤害。</summary>
public sealed class FusionLondonPlanePower : ModPowerTemplate
{
    public decimal UncommonOrLowerBonus { get; set; }
    public decimal CommonOrLowerBonus { get; set; }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/london_plane.ctex", "res://Viridis/images/powers/london_plane.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_LONDON_PLANE_POWER.title");

    public override LocString Description
    {
        get
        {
            var description = new LocString("powers", "VIRIDIS_POWER_FUSION_LONDON_PLANE_POWER.description");
            description.Add("UncommonBonus", (int)Math.Round(UncommonOrLowerBonus * 100m));
            description.Add("CommonBonus", (int)Math.Round(CommonOrLowerBonus * 100m));
            return description;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (cardSource is null || cardSource.Owner != Owner.Player || target is { IsEnemy: false })
            return 1m;
        return 1m + BonusFor(cardSource.Rarity);
    }

    public override decimal ModifyBlockMultiplicative(
        Creature target,
        decimal amount,
        ValueProp props,
        CardModel? card,
        CardPlay? cardPlay)
    {
        if (card is null || card.Owner != Owner.Player)
            return 1m;
        return 1m + BonusFor(card.Rarity);
    }

    private decimal BonusFor(CardRarity rarity)
    {
        decimal bonus = 0m;
        if (rarity <= CardRarity.Uncommon)
            bonus += UncommonOrLowerBonus;
        if (rarity <= CardRarity.Common)
            bonus += CommonOrLowerBonus;
        return bonus;
    }
}
