using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Pools;
using Viridis.Cultivate;
using Viridis.Characters;
using Viridis.Hype;

namespace Viridis.Cards;

/// <summary>打击：1 费 6（9）伤害。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionPineNeedle")]
[RegisterCharacterStarterCard(typeof(ViridisCharacter), 4)]
public sealed class PineNeedle : CultivateCard
{
    public PineNeedle() : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy) { }

    protected override HashSet<CardTag> CanonicalTags => [CardTag.Strike];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new DamageVar(6m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is not null)
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                .FromCard(this, play)
                .Targeting(play.Target)
                .Execute(ctx);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

/// <summary>防御：1 费 5（8）格挡。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionRootGuard")]
[RegisterCharacterStarterCard(typeof(ViridisCharacter), 4)]
public sealed class RootGuard : CultivateCard
{
    public RootGuard() : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override HashSet<CardTag> CanonicalTags => [CardTag.Defend];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new[] { new BlockVar(5m, ValueProp.Move) };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        ViridisMotion.Play(play.Player, ViridisMotion.Defend);
        await Block(ctx, play, DynamicVars.Block.BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3m);
}

/// <summary>种植：1（0）费，栽培 1 张手牌并抽 1 张牌。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionPlant")]
[RegisterCharacterStarterCard(typeof(ViridisCharacter), 1)]
public sealed class Plant : CultivateCard
{
    public Plant() : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;


    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await CardPileCmd.Draw(ctx, 1m, play.Player);
        await CultivateSystem.CultivateFromHand(ctx, play.Player, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

/// <summary>微小种子：1 费，打出与栽培时造成 4（5）《6》伤害并获得 4（5）《6》格挡；可升级 2 次且提升稀有度。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionTinySeed")]
[RegisterCharacterStarterCard(typeof(ViridisCharacter), 1)]
[RegisterArchaicToothTranscendence(typeof(SmallPine))]
public sealed class TinySeed : CultivateCard
{
    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [CultivateTips.Cultivate];

    public TinySeed() : base(1, CardType.Attack, CardRarity.Basic, TargetType.RandomEnemy) { }

    public override bool GainsBlock => true;

    public override int MaxUpgradeLevel => 2;

    public override CardRarity Rarity => CurrentUpgradeLevel switch
    {
        0 => CardRarity.Basic,
        1 => CardRarity.Uncommon,
        _ => CardRarity.Rare
    };

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new DynamicVar[]
        {
            new DamageVar(4m, ValueProp.Move),
            new BlockVar(4m, ValueProp.Move),
        };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Trigger(ctx, play.Player, play);

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player)
        => await Trigger(ctx, player, null);

    protected override void OnUpgrade()
    {
        decimal bonus = CurrentUpgradeLevel == 1 ? 2m : 3m;
        DynamicVars.Damage.UpgradeValueBy(bonus);
        DynamicVars.Block.UpgradeValueBy(bonus);
    }

    private async Task Trigger(PlayerChoiceContext ctx, Player player, CardPlay? play)
    {
        var state = player.Creature.CombatState;
        if (state is not null)
        {
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                .FromCard(this, play)
                .TargetingRandomOpponents(state)
                .WithHitFx("vfx/vfx_attack_slash")
                .Execute(ctx);
        }

        await CreatureCmd.GainBlock(player.Creature, DynamicVars.Block.BaseValue, BlockProps.card, play);
    }
}

/// <summary>枼绿素出击：0 费，造成等同于当前同接的伤害；升级后保留。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionChlorophyllStrike")]
[RegisterCharacterStarterCard(typeof(ViridisCharacter), 1)]
public sealed class ChlorophyllStrike : CultivateCard, IHypeCard
{
    public ChlorophyllStrike() : base(0, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new DynamicVar[]
        {
            new CalculationBaseVar(0m),
            new ExtraDamageVar(1m),
            new CalculatedDamageVar(ValueProp.Move).WithMultiplier((card, _) => HypeSystem.GetAmount(card.Owner)),
        };

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { ViewerCountKeyword.Value };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is null)
            return;

        await DamageCmd.Attack(DynamicVars.CalculatedDamage)
            .FromCard(this, play)
            .Targeting(play.Target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(ctx);
    }

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}

/// <summary>周表：【1】（0）费-初始-技能。从“厕纸”和“晚上好！”中选择一张打出。消耗性7。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionWeeklySchedule")]
[RegisterCharacterStarterCard(typeof(ViridisCharacter), 1)]
public sealed class WeeklySchedule : PlaceholderArtCard, IHypeCard
{
    public WeeklySchedule() : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { ConsumableKeyword.Value };

    protected override IEnumerable<DynamicVar> CanonicalVars => new[] { new IntVar("Consumable", 7m) };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<ToiletPaper>(),
        HoverTipFactory.FromCard<GoodEvening>(),
    ];

    // The engine chooses the destination before OnPlay decrements the counter.
    protected override CardLocation GetResultLocationForCardPlay()
    {
        if (DynamicVars["Consumable"].BaseValue <= 1)
            ExhaustOnNextPlay = true;
        return base.GetResultLocationForCardPlay();
    }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (DynamicVars["Consumable"].BaseValue <= 0)
            return;

        var combat = play.Player.Creature.CombatState;
        if (combat is not null)
        {
            var options = new MegaCrit.Sts2.Core.Models.CardModel[]
            {
                combat.CreateCard<ToiletPaper>(play.Player),
                combat.CreateCard<GoodEvening>(play.Player),
            };

            var chosen = await CardSelectCmd.FromChooseACardScreen(ctx, options, play.Player, canSkip: false);
            if (chosen is not null)
                await CardCmd.AutoPlay(ctx, chosen, null);
        }

        int remaining = Math.Max(0, (int)DynamicVars["Consumable"].BaseValue - 1);
        DynamicVars["Consumable"].BaseValue = remaining;
        // A replay can spend the last use after the original destination was chosen.
        if (remaining == 0 && play.PlayIndex > 0 && play.ResultPile == PileType.Discard
            && play.Card.Pile?.Type == PileType.Play)
            await CardCmd.Exhaust(ctx, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}
