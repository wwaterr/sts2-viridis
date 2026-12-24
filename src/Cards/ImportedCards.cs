using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

/// <summary>已回旋：1费-普通-技能。（保留。）反转你的考子/反踩。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBoomerang")]
public sealed class Boomerang : PlaceholderArtCard, IHypeCard
{
    public Boomerang() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromKeyword(KaoziKeyword.Value),
        HoverTipFactory.FromKeyword(AntiStompKeyword.Value),
    ];

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => HypeSystem.InvertPolarity(ctx, play.Player, this);

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}

/// <summary>大睡：0费-罕见-技能。获得6（8）点格挡，将一张厕纸（厕纸+）放在抽牌堆顶。下回合开始时，将一张忘记浇水！加入手牌。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBigSleep")]
public sealed class BigSleep : PlaceholderArtCard, IHypeCard
{
    public BigSleep() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(6m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<ToiletPaper>(IsUpgraded),
        HoverTipFactory.FromCard<ForgotToWater>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);

        if (play.Player.Creature?.CombatState is { } combat)
        {
            var toiletPaper = combat.CreateCard<ToiletPaper>(play.Player);
            if (IsUpgraded)
                CardCmd.Upgrade(toiletPaper, CardPreviewStyle.None);
            await CardPileCmd.AddGeneratedCardToCombat(toiletPaper, PileType.Draw, play.Player, CardPilePosition.Top);
        }

        if (play.Player.Creature is { } creature)
            await PowerCmd.Apply<FusionBigSleepNextTurnPower>(ctx, creature, 1m, creature, this, silent: true);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(2m);
}

/// <summary>忘记浇水！：1费-衍生-状态。消耗。在手牌中时，待收获的牌无法收获，回合结束时枯萎。</summary>
[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionForgotToWater")]
public sealed class ForgotToWater : PlaceholderArtCard
{
    public ForgotToWater() : base(1, CardType.Status, CardRarity.Token, TargetType.Self) { }

    public override bool CanBeGeneratedInCombat => false;

    public override int MaxUpgradeLevel => 0;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        [CultivateTips.Harvest, CultivateTips.Wither];

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) => Task.CompletedTask;
}

/// <summary>小女孩月季：X费-先古-攻击。造成10（13）点伤害X次，获得X点能量。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLittleGirlRose")]
public sealed class LittleGirlRose : AncientPlaceholderArtCard
{
    public LittleGirlRose() : base(0, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    protected override bool HasEnergyCostX => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(10m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int x = ResolveEnergyXValue();
        if (x > 0 && ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, DynamicVars.Damage.BaseValue, hits: x);

        if (x > 0)
            await Energy(ctx, play, x);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

/// <summary>二球悬铃木：1费-先古-能力。罕见及以下卡牌提供的格挡与对敌方伤害提升40%（60%）；普通及以下再提升40%（90%）。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLondonPlane")]
public sealed class LondonPlane : AncientPlaceholderArtCard
{
    public LondonPlane() : base(1, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        [HoverTipFactory.FromPower<FusionLondonPlanePower>()];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new IntVar("UncommonBonus", 40m),
        new IntVar("CommonBonus", 40m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var power = await PowerCmd.Apply<FusionLondonPlanePower>(
            ctx, play.Player.Creature, 1m, play.Player.Creature, this);
        if (power is null)
            return;

        power.UncommonOrLowerBonus += DynamicVars["UncommonBonus"].BaseValue / 100m;
        power.CommonOrLowerBonus += DynamicVars["CommonBonus"].BaseValue / 100m;
    }

    protected override void OnUpgrade()
    {
        DynamicVars["UncommonBonus"].UpgradeValueBy(20m);
        DynamicVars["CommonBonus"].UpgradeValueBy(50m);
    }
}

/// <summary>雪梨骑士：2费-罕见-攻击。获得4层反踩。随机造成2（3）次伤害，每次基础伤害等于反踩层数加栽培区牌数。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionDegreeSnob")]
public sealed class DegreeSnob : PlaceholderArtCard, IHypeCard
{
    public DegreeSnob() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.RandomEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => [AntiStompKeyword.Value];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Cultivate,
        HoverTipFactory.FromPower<FusionAntiStompPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(0m),
        new ExtraDamageVar(1m),
        new CalculatedDamageVar(ValueProp.Move)
            .WithMultiplier((card, _) =>
                HypeSystem.AntiStompStacks(card.Owner) + CultivateSystem.PileCount(card.Owner)),
        new IntVar("Hits", 2m),
        new AntiStompGainVar(4m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["FusionAntiStompPower"].BaseValue, this);

        var state = play.Player.Creature.CombatState;
        if (state is null)
            return;

        int hits = (int)DynamicVars["Hits"].BaseValue;
        await DamageCmd.Attack(DynamicVars.CalculatedDamage)
            .WithHitCount(hits)
            .FromCard(this, play)
            .TargetingRandomOpponents(state)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(ctx);
    }

    protected override void OnUpgrade() => DynamicVars["Hits"].UpgradeValueBy(1m);
}

/// <summary>隐藏行踪：X费-罕见-技能。获得X层残影与反踩；打出与栽培时获得5（6）点格挡X次，升级后打出时额外获得1次。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionHiddenTrail")]
public sealed class HiddenTrail : PlaceholderArtCard, IHypeCard
{
    public HiddenTrail() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override bool HasEnergyCostX => true;

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [AntiStompKeyword.Value];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(5m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<BlurPower>(),
        HoverTipFactory.FromPower<FusionAntiStompPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int x = ResolveEnergyXValue();
        if (x > 0)
        {
            await Apply<BlurPower>(ctx, play, play.Player.Creature, x);
            // GainAntiStomp applies the normal Kaozi doubling and cancellation rules.
            await HypeSystem.GainAntiStomp(ctx, play.Player, x, this);
        }

        int times = x + (IsUpgraded ? 1 : 0);
        for (int i = 0; i < times; i++)
            await Block(ctx, play, DynamicVars.Block.BaseValue);
    }

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player)
    {
        // X-cost cards are treated as one turn / one X when cultivated.
        int x = CultivateSystem.XOf(this);
        for (int i = 0; i < x; i++)
            await CreatureCmd.GainBlock(player.Creature, DynamicVars.Block.BaseValue, BlockProps.card, null);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(1m);
}

/// <summary>随机掉落：2费-罕见-能力。每回合开始时，将一张厕纸（厕纸+）加入手牌。每当你打出厕纸时，获得与其提供反踩相等的活力。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionRandomDrop")]
public sealed class RandomDrop : PlaceholderArtCard, IHypeCard
{
    public RandomDrop() : base(2, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<ToiletPaper>(IsUpgraded),
        HoverTipFactory.FromPower<VigorPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var power = await PowerCmd.Apply<FusionRandomDropPower>(
            ctx, play.Player.Creature, 1m, play.Player.Creature, this);
        if (power is not null && IsUpgraded)
            power.UpgradedStacks++;
    }

    protected override void OnUpgrade()
    {
        // Upgrading changes the generated Toilet Paper to its upgraded version.
    }
}

/// <summary>奶龙变声器：3费-稀有-能力。唱/歌牌增加获得3（4）层反踩；所有提供反踩的牌耗能减1并随机造成等同同接的伤害。打出一张歌回124（+）。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionNailongVoiceChanger")]
public sealed class NailongVoiceChanger : PlaceholderArtCard, IHypeCard
{
    public NailongVoiceChanger() : base(3, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new AntiStompGainIntVar("AntiBonus", 3m)];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<HeavenlyMelody>(IsUpgraded),
        HoverTipFactory.FromPower<FusionAntiStompPower>(),
        HoverTipFactory.FromKeyword(ViewerCountKeyword.Value),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<FusionNailongVoiceChangerPower>(
            ctx, play, play.Player.Creature, DynamicVars["AntiBonus"].BaseValue);

        if (play.Player.Creature.CombatState is not { } combat)
            return;

        var melody = combat.CreateCard<HeavenlyMelody>(play.Player);
        if (IsUpgraded)
            CardCmd.Upgrade(melody, CardPreviewStyle.None);
        await CardCmd.AutoPlay(ctx, melody, null);
        HypeCardPreview.RefreshNow(play.Player);
    }

    protected override void OnUpgrade() => DynamicVars["AntiBonus"].UpgradeValueBy(1m);
}
