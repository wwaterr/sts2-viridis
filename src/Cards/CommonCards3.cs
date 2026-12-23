using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;

namespace Viridis.Cards;

// ---------- 第三组普通牌 ----------

[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionToiletPaper")]
public sealed class ToiletPaper : PlaceholderArtCard
{
    public ToiletPaper() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self) { }

    public override CardAssetProfile AssetProfile =>
        new(PortraitPath: CultivateCard.PortraitFor(GetType()));

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Exhaust,
        AntiStompKeyword.Value
    };

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(2),
        new AntiStompGainVar(2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, play.Player);
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["FusionAntiStompPower"].BaseValue, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Cards.UpgradeValueBy(1m);
        DynamicVars["FusionAntiStompPower"].UpgradeValueBy(1m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionProtection")]
public sealed class Protection : PlaceholderArtCard
{
    public Protection() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override CardAssetProfile AssetProfile =>
        new(PortraitPath: CultivateCard.PortraitFor(GetType()));

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { ViewerCountKeyword.Value };

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(5m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        int viewer = HypeSystem.GetAmount(play.Player);
        if (viewer > 0)
            await Block(ctx, play, viewer);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionApplause")]
public sealed class Applause : PlaceholderArtCard
{
    public Applause() : base(2, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<WeakPower>()
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(14m, ValueProp.Move),
        new PowerVar<WeakPower>(2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is null)
            return;

        await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);
        await Apply<WeakPower>(ctx, play, play.Target, DynamicVars["WeakPower"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars["WeakPower"].UpgradeValueBy(1m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionDocumentary")]
public sealed class Documentary : PlaceholderArtCard
{
    public Documentary() : base(2, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { KaoziKeyword.Value };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionNextCultivateEnergyPower>(),
        CultivateTips.Cultivate
    ];

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(13m, ValueProp.Move),
        new KaoziGainVar(1m),
        new EnergyVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await HypeSystem.GainKaozi(ctx, play.Player, (int)DynamicVars["FusionKaoziPower"].BaseValue, this);
        await Apply<FusionNextCultivateEnergyPower>(ctx, play, play.Player.Creature, 1m);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(3m);
        DynamicVars["FusionKaoziPower"].UpgradeValueBy(1m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBrainDeadGame")]
public sealed class BrainDeadGame : PlaceholderArtCard
{
    public BrainDeadGame() : base(3, CardType.Attack, CardRarity.Common, TargetType.AllEnemies) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { ViewerCountKeyword.Value };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int multiplier = IsUpgraded ? 6 : 4;
        decimal damage = HypeSystem.GetAmount(play.Player) * (decimal)multiplier;
        if (damage > 0)
            await HitAll(ctx, play, damage);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionConfrontation")]
public sealed class Confrontation : PlaceholderArtCard
{
    public Confrontation() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { AntiStompKeyword.Value };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [HoverTipFactory.FromPower<FusionTempStrengthPower>()];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(5m, ValueProp.Move),
        new AntiStompGainVar(2m),
        new PowerVar<FusionTempStrengthPower>(2m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is null)
            return;

        await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["FusionAntiStompPower"].BaseValue, this);
        await Apply<FusionTempStrengthPower>(ctx, play, play.Player.Creature, DynamicVars["FusionTempStrengthPower"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars["FusionAntiStompPower"].UpgradeValueBy(1m);
        DynamicVars["FusionTempStrengthPower"].UpgradeValueBy(1m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSingAnywhere")]
public sealed class SingAnywhere : PlaceholderArtCard
{
    public SingAnywhere() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<HeavenlyMelody>()
    ];

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(6m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);

        var combatState = play.Player.Creature.CombatState;
        if (combatState is null)
            return;

        var melody = combatState.CreateCard<HeavenlyMelody>(play.Player);
        PileType pile = play.Player.RunState.Rng.Niche.NextInt(3) switch
        {
            0 => PileType.Draw,
            1 => PileType.Hand,
            _ => PileType.Discard
        };
        var result = await CardPileCmd.AddGeneratedCardToCombat(melody, pile, play.Player);
        // Hand placement (including overflow) already has a native animation.
        if (pile != PileType.Hand && result.success && result.cardAdded.Pile?.Type is PileType.Draw or PileType.Discard)
            CardCmd.PreviewCardPileAdd(result, 0.4f);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3m);
}
