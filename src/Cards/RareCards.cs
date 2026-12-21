using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Pools;
using Viridis.Hype;

namespace Viridis.Cards;

// ---------- 稀有牌 ----------

public sealed class FusionDormantAncientTree : CultivateCard
{
    public FusionDormantAncientTree() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionAncientTreePower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new IntVar("BonusBlock", 0m) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var owner = play.Player.Creature;
        var power = await PowerCmd.Apply<FusionAncientTreePower>(ctx, owner, 1m, owner, this);
        if (power is not null)
            power.BonusBlock = Math.Max(power.BonusBlock, DynamicVars["BonusBlock"].BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars["BonusBlock"].UpgradeValueBy(2m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionForestLord")]
public sealed class ForestLord : CultivateCard
{
    public ForestLord() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var power = await PowerCmd.Apply<FusionForestLordPower>(ctx, play.Player.Creature, 1m, play.Player.Creature, this);
        if (power is not null && IsUpgraded)
            power.BothStacks++;
    }

    protected override void OnUpgrade()
    {
    }
}

public sealed class FusionDormantAllGrowth : CultivateCard
{
    protected override bool ShowsGrowKeyword => true;

    public FusionDormantAllGrowth() : base(2, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new CardsVar(2)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await CultivateSystem.Grow(ctx, play.Player, 3);
        await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, play.Player);
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

public sealed class FusionDormantRainOfChange : CultivateCard
{
    public FusionDormantRainOfChange() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(8m, ValueProp.Move) };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(WitherKeyword.Value)
    };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int n = await CultivateSystem.WitherAll(ctx, play.Player);
        var combat = play.Player.Creature.CombatState;
        if (combat is null)
            return;

        for (int i = 0; i < n; i++)
        {
            var target = play.Player.RunState.Rng.CombatTargets.NextItem(combat.HittableEnemies);
            if (target is null)
                break;

            await CreatureCmd.Damage(ctx, target, DynamicVars.Damage.BaseValue, DamageProps.card, this, play);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

public sealed class FusionDormantCanopy : CultivateCard
{
    public FusionDormantCanopy() : base(3, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new PowerVar<FusionCanopyPower>(2m), new EnergyVar(2)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionCanopyPower>(ctx, play, play.Player.Creature, DynamicVars["FusionCanopyPower"].BaseValue);

    protected override void OnUpgrade()
    {
        DynamicVars["FusionCanopyPower"].UpgradeValueBy(1m);
        DynamicVars["Energy"].UpgradeValueBy(1m);
    }
}

public sealed class FusionDormantSporeCloud : CultivateCard
{
    public FusionDormantSporeCloud() : base(2, CardType.Skill, CardRarity.Rare, TargetType.AllEnemies) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new PowerVar<WeakPower>(3m), new PowerVar<VulnerablePower>(2m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await ApplyAll<WeakPower>(ctx, play, DynamicVars["WeakPower"].BaseValue);
        await ApplyAll<VulnerablePower>(ctx, play, DynamicVars["VulnerablePower"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["WeakPower"].UpgradeValueBy(1m);
        DynamicVars["VulnerablePower"].UpgradeValueBy(1m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionClone")]
public sealed class Clone : CultivateCard
{
    public Clone() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new IntVar("Copies", 1m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_CLONE.selectionScreenPrompt"), 1);
        var selected = await CardSelectCmd.FromHand(ctx, play.Player, prefs, null, this);
        if (selected.FirstOrDefault() is not { } card)
            return;

        int copies = (int)DynamicVars["Copies"].BaseValue;
        var clones = new List<CardModel>();
        for (int i = 0; i < copies; i++)
            clones.Add(card.CreateClone());

        await CardPileCmd.AddGeneratedCardsToCombat(clones, PileType.Hand, play.Player);
    }

    protected override void OnUpgrade() => DynamicVars["Copies"].UpgradeValueBy(1m);
}

public sealed class FusionDormantSpringRitual : CultivateCard
{
    public FusionDormantSpringRitual() : base(2, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await CultivateSystem.SetAllTurns(ctx, play.Player, 0);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

public sealed class FusionDormantStranglerFig : CultivateCard
{
    public FusionDormantStranglerFig() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<VulnerablePower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(15m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is null)
            return;

        await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);
        await Apply<VulnerablePower>(ctx, play, play.Target, Pile(play));
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

public sealed class FusionDormantDeepRoot : CultivateCard
{
    public FusionDormantDeepRoot() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionDeepRootPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionDeepRootPower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

public sealed class FusionDormantSpringCycle : CultivateCard
{
    protected override bool ShowsGrowKeyword => true;

    public FusionDormantSpringCycle() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }


    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>

    [

        HoverTipFactory.FromPower<FusionSpringCyclePower>(),

    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionSpringCyclePower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLeafStorm")]
public sealed class LeafStorm : CultivateCard
{
    public LeafStorm() : base(1, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(8m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int harvests = play.Player.Creature.GetPower<FusionCultivateFieldPower>()?.HarvestCount ?? 0;
        await HitAll(ctx, play, DynamicVars.Damage.BaseValue, 1 + harvests);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

public sealed class FusionDormantMotherPlant : CultivateCard
{
    public FusionDormantMotherPlant() : base(3, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionMotherPlantPower>(),
    ];

    protected override bool ShowsCultivateKeyword => true;

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionMotherPlantPower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionExtremeGrowth")]
public sealed class ExtremeGrowth : CultivateCard
{
    public ExtremeGrowth() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await CultivateSystem.SetAllTurns(ctx, play.Player, 0);

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLeafVein")]
public sealed class LeafVein : CultivateCard
{
    public LeafVein() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionLeafVeinPower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Innate);
}

public sealed class FusionDormantLignify : CultivateCard
{
    public FusionDormantLignify() : base(2, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Retain];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new BlockVar(20m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Block(ctx, play, DynamicVars.Block.BaseValue);

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4m);
}

public sealed class FusionDormantSymbiosis : CultivateCard
{
    public FusionDormantSymbiosis() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionSymbiosisPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<FusionSymbiosisPower>(3m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionSymbiosisPower>(ctx, play, play.Player.Creature, DynamicVars["FusionSymbiosisPower"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["FusionSymbiosisPower"].UpgradeValueBy(1m);
}

public sealed class FusionDormantHumusCycle : CultivateCard
{
    public FusionDormantHumusCycle() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionHumusCyclePower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionHumusCyclePower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

public sealed class FusionDormantGrowthPeriod : CultivateCard
{
    public FusionDormantGrowthPeriod() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<MachineLearningPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<MachineLearningPower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Innate);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionCatkin")]
public sealed class Catkin : CultivateCard
{
    public Catkin() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Exhaust);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new IntVar("Count", 1m)];

    protected override bool ShowsCultivateKeyword => true;

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var hand = play.Player.PlayerCombatState?.Hand;
        int missing = CardPile.MaxCardsInHand - (hand?.Cards.Count ?? CardPile.MaxCardsInHand);
        if (missing > 0)
            await CardPileCmd.Draw(ctx, missing, play.Player);

        int count = (int)DynamicVars["Count"].BaseValue;
        for (int i = 0; i < count; i++)
        {
            if (!await CultivateSystem.CultivateFromHand(ctx, play.Player, this))
                break;
        }
    }

    protected override void OnUpgrade() => DynamicVars["Count"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionWitherBloom")]
public sealed class WitherBloom : CultivateCard
{
    public WitherBloom() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(WitherKeyword.Value)
    };

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new IntVar("Gain", 2m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int n = await CultivateSystem.WitherAll(ctx, play.Player);
        if (n <= 0)
            return;

        int gain = (int)DynamicVars["Gain"].BaseValue;
        await PowerCmd.Apply<StrengthPower>(ctx, play.Player.Creature, gain * n, play.Player.Creature, this);
        await PowerCmd.Apply<DexterityPower>(ctx, play.Player.Creature, gain * n, play.Player.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["Gain"].UpgradeValueBy(1m);
}

public sealed class FusionDormantPhotosyntheticStorm : CultivateCard
{
    public FusionDormantPhotosyntheticStorm() : base(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(10m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is null)
            return;

        int hits = 1 + Pile(play);
        for (int i = 0; i < hits && play.Target.IsAlive; i++)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}
