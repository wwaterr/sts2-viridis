using System.Linq;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;
using Viridis.Powers;
using MegaCrit.Sts2.Core.HoverTips;

namespace Viridis.Cards;

// ---------- 罕见牌 ----------

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionGymnosperm")]
public sealed class Gymnosperm : CultivateCard
{
    public Gymnosperm() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    public override ModelId? TargetedHarvestCardId => ModelDb.Card<PteridophyteTears>().Id;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionKaoziPower>(),
        CultivateTips.TargetedHarvest,
        HoverTipFactory.FromCard<PteridophyteTears>(IsUpgraded),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new PowerVar<FusionMuleDutyPower>(2m) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionMuleDutyPower>(ctx, play, play.Player.Creature, DynamicVars["FusionMuleDutyPower"].BaseValue);

    public override async Task OnCultivated(PlayerChoiceContext ctx, MegaCrit.Sts2.Core.Entities.Players.Player player)
        => await PowerCmd.Apply<FusionMuleDutyPower>(ctx, player.Creature, DynamicVars["FusionMuleDutyPower"].BaseValue, player.Creature, this);

    protected override void OnUpgrade() => DynamicVars["FusionMuleDutyPower"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionGymnospermAccelerateOption")]
public sealed class GymnospermAccelerateOption : PlaceholderArtCard
{
    public GymnospermAccelerateOption() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self) { }

    public override bool CanBeGeneratedInCombat => false;
}

[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionGymnospermDelayOption")]
public sealed class GymnospermDelayOption : PlaceholderArtCard
{
    public GymnospermDelayOption() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self) { }

    public override bool CanBeGeneratedInCombat => false;
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionTransplant")]
public sealed class Transplant : CultivateCard
{
    public Transplant() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Exhaust);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var hand = play.Player.PlayerCombatState?.Hand;
        if (hand is null || hand.Cards.Count == 0)
            return;

        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_TRANSPLANT_PROMPT"), 1)
        {
            Cancelable = false,
            RequireManualConfirmation = false
        };
        var selected = await CardSelectCmd.FromHand(ctx, play.Player, prefs, c => c != this, this);
        var card = selected?.FirstOrDefault();
        if (card is null)
            return;

        await CardCmd.AutoPlay(ctx, card, null);
        if (card.Pile is { IsCombatPile: true })
            await CultivateSystem.Cultivate(ctx, play.Player, card);
        else if (card.Type == CardType.Power)
            await CultivateSystem.CultivateCopy(ctx, play.Player, card);
    }

    protected override void OnUpgrade() => RemoveKeyword(CardKeyword.Exhaust);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionRootNetwork")]
public sealed class RootNetwork : CultivateCard
{
    public RootNetwork() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new PowerVar<FusionRootNetworkPower>(3m) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionRootNetworkPower>(ctx, play, play.Player.Creature, DynamicVars["FusionRootNetworkPower"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["FusionRootNetworkPower"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMycorrhiza")]
public sealed class Mycorrhiza : CultivateCard
{
    public Mycorrhiza() : base(2, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new PowerVar<FusionMycorrhizaPower>(1m) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionMycorrhizaPower>(ctx, play, play.Player.Creature, DynamicVars["FusionMycorrhizaPower"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["FusionMycorrhizaPower"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionVineEntangle")]
public sealed class VineEntangle : CultivateCard
{
    public VineEntangle() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<StrengthPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new DynamicVar[]
        {
            new DamageVar(12m, ValueProp.Move),
            new IntVar("StrengthLoss", 6m),
        };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is null)
            return;

        await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);
        await Apply<FusionViridisTempStrengthDownPower>(ctx, play, play.Target, DynamicVars["StrengthLoss"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
        DynamicVars["StrengthLoss"].UpgradeValueBy(3m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionDivision")]
public sealed class Division : CultivateCard
{
    public Division() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar("Copies", 2m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await CultivateSystem.CultivateWithCopies(ctx, play.Player, this, DynamicVars["Copies"].IntValue);

    protected override void OnUpgrade() => DynamicVars["Copies"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionTerminalBud")]
public sealed class TerminalBud : CultivateCard
{
    public TerminalBud() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(6m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);

        await CardPileCmd.Draw(ctx, 1m, play.Player);

        var extra = CultivateSystem.PileCount(play.Player);
        if (extra > 0)
            await CardPileCmd.Draw(ctx, extra, play.Player);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLeafWhirl")]
public sealed class LeafWhirl : CultivateCard
{
    public LeafWhirl() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(5m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);

        var discard = play.Player.PlayerCombatState?.DiscardPile.Cards;
        if (discard is null || discard.Count == 0)
            return;

        var card = discard[play.Player.RunState.Rng.CombatCardSelection.NextInt(discard.Count)];
        await CardPileCmd.Add(card, PileType.Hand);
        // Both versions may recover Leaf Whirl, but it pays its normal cost.
        // Keep discounts granted by other cards and relics intact.
        if (card.GetType().Name != nameof(LeafWhirl))
            card.EnergyCost.SetThisTurnOrUntilPlayed(0, reduceOnly: true);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSucker")]
public sealed class Sucker : CultivateCard
{
    public Sucker() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => new[] { new IntVar("Count", 1m) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await CultivateSystem.CultivateFromAllPiles(
            ctx, play.Player, this, DynamicVars["Count"].IntValue);

    protected override void OnUpgrade() => DynamicVars["Count"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLandedRoot")]
public sealed class LandedRoot : CultivateCard
{
    public LandedRoot() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<PlatingPower>(),
        HoverTipFactory.FromPower<DexterityPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new PowerVar<PlatingPower>(1m) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionLandedRootPower>(ctx, play, play.Player.Creature, DynamicVars["PlatingPower"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["PlatingPower"].UpgradeValueBy(1m);
}


public sealed class FusionDormantOldTreeRoots : CultivateCard
{
    public FusionDormantOldTreeRoots() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new PowerVar<FusionOldTreeRootsPower>(10m) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionOldTreeRootsPower>(ctx, play, play.Player.Creature, DynamicVars["FusionOldTreeRootsPower"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["FusionOldTreeRootsPower"].UpgradeValueBy(3m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionPollen")]
public sealed class Pollen : CultivateCard
{
    public Pollen() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<WeakPower>(),
        HoverTipFactory.FromPower<VulnerablePower>(),
    ];

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<WeakPower>(2m),
        new PowerVar<VulnerablePower>(2m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is not null)
        {
            await Apply<WeakPower>(ctx, play, play.Target, DynamicVars["WeakPower"].BaseValue);
            await Apply<VulnerablePower>(ctx, play, play.Target, DynamicVars["VulnerablePower"].BaseValue);
        }

        await CultivateSystem.CultivateFromHand(ctx, play.Player, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["WeakPower"].UpgradeValueBy(1m);
        DynamicVars["VulnerablePower"].UpgradeValueBy(1m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionApicalGrowth")]
public sealed class ApicalGrowth : CultivateCard
{
    protected override bool ShowsGrowKeyword => true;

    public ApicalGrowth() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new DynamicVar[]
        {
            new DamageVar(14m, ValueProp.Move),
            new PowerVar<StrengthPower>(1m),
            new IntVar("Grow", 1m),
        };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        ..base.CardSpecificHoverTips,
        HoverTipFactory.FromPower<StrengthPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is null)
            return;

        await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);
        await CultivateSystem.Grow(ctx, play.Player, (int)DynamicVars["Grow"].BaseValue);
        int harvested = play.Player.Creature.GetPower<FusionCultivateFieldPower>()?.HarvestCount ?? 0;
        await Apply<StrengthPower>(ctx, play, play.Player.Creature, DynamicVars["StrengthPower"].BaseValue + harvested);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(4m);
        DynamicVars["StrengthPower"].UpgradeValueBy(1m);
        DynamicVars["Grow"].UpgradeValueBy(1m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionFlowerBud")]
public sealed class FlowerBud : CultivateCard
{
    public FlowerBud() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [CultivateTips.Cultivate, CultivateTips.Harvest];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(6m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<FusionFlowerBudPower>(ctx, play, play.Player.Creature, DynamicVars.Damage.BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

public sealed class FusionDormantMyceliumSpread : CultivateCard
{
    public FusionDormantMyceliumSpread() : base(0, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies) { }

    protected override bool HasEnergyCostX => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new DynamicVar[]
        {
            new DamageVar(4m, ValueProp.Move),
            new PowerVar<PoisonPower>(3m),
        };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<PoisonPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (CombatState is not { } combat)
            return;

        var hits = ResolveEnergyXValue();
        for (var i = 0; i < hits; i++)
        {
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                .FromCard(this, play).TargetingAllOpponents(combat).Execute(ctx);
            await ApplyAll<PoisonPower>(ctx, play, DynamicVars["PoisonPower"].BaseValue);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
        DynamicVars["PoisonPower"].UpgradeValueBy(2m);
    }
}

public sealed class FusionDormantNeedleRain : CultivateCard
{
    public FusionDormantNeedleRain() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new DynamicVar[]
        {
            new DamageVar(2m, ValueProp.Move),
            new IntVar("Hits", 8m),
        };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await HitAll(ctx, play, DynamicVars.Damage.BaseValue, hits: (int)DynamicVars["Hits"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["Hits"].UpgradeValueBy(4m);
}

public sealed class FusionDormantTrunk : CultivateCard
{
    public FusionDormantTrunk() : base(3, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(25m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await HitAll(ctx, play, DynamicVars.Damage.BaseValue);

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(7m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLeafLitter")]
public sealed class LeafLitter : CultivateCard
{
    public LeafLitter() : base(3, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override bool ShowsGrowKeyword => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new BlockVar(15m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await CultivateSystem.Grow(ctx, play.Player, 1);

        var power = await PowerCmd.Apply<FusionLeafLitterPower>(ctx, play.Player.Creature,
            DynamicVars.Block.BaseValue, play.Player.Creature, this);
        if (power is not null)
            power.BlockValue = DynamicVars.Block.BaseValue;
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4m);
}
