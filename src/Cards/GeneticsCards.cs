using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Enchantments;
using Viridis.Hype;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

/// <summary>大睡：0费-罕见-技能。获得【2】（1）能量。打出一张厕纸。下回合开始时，在手牌中加入一张忘记浇水！。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBigSleep")]
public sealed class BigSleep : PlaceholderArtCard
{
    public BigSleep() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new EnergyVar(2)];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<ToiletPaper>(),
        HoverTipFactory.FromCard<ForgotToWater>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Energy(ctx, play, (int)DynamicVars.Energy.BaseValue);

        if (play.Player.Creature?.CombatState is { } combat)
        {
            var tp = combat.CreateCard<ToiletPaper>(play.Player);
            await CardCmd.AutoPlay(ctx, tp, null);
        }

        if (play.Player.Creature is { } creature)
            await PowerCmd.Apply<FusionBigSleepNextTurnPower>(ctx, creature, 1m, creature, this, silent: true);
    }

    protected override void OnUpgrade() => DynamicVars.Energy.UpgradeValueBy(-1m);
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

/// <summary>小女孩月季：X费-先古-攻击。造成等同于同接的伤害X（+1）次。获得X点能量。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLittleGirlRose")]
public sealed class LittleGirlRose : AncientPlaceholderArtCard, IHypeCard
{
    public LittleGirlRose() : base(0, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    protected override bool HasEnergyCostX => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(ViewerCountKeyword.Value);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(0m),
        new ExtraDamageVar(1m),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier((card, _) => HypeSystem.GetAmount(card.Owner)),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int x = ResolveEnergyXValue();
        int hits = x + (IsUpgraded ? 1 : 0);
        if (hits > 0 && ResolveEnemy(play) is { } target)
        {
            await DamageCmd.Attack(DynamicVars.CalculatedDamage)
                .WithHitCount(hits)
                .FromCard(this, play)
                .Targeting(target)
                .Execute(ctx);
        }

        if (x > 0)
            await Energy(ctx, play, x);
    }
}

/// <summary>表观遗传：3费-普通-攻击。造成15点伤害，生长【1】（2）。本回合内所有待收获牌首次打出耗能变为0。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionEpigenetics")]
public sealed class Epigenetics : PlaceholderArtCard
{
    public Epigenetics() : base(3, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override bool ShowsGrowKeyword => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(15m, ValueProp.Move),
        new IntVar("Grow", 1m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, DynamicVars.Damage.BaseValue);

        if (play.Player.Creature is { } creature)
            await Apply<FusionEpigeneticsPower>(ctx, play, creature, 1m);

        await CultivateSystem.Grow(ctx, play.Player, (int)DynamicVars["Grow"].BaseValue);
        CultivateSystem.ApplyEpigeneticsToReadyCards(play.Player);
    }

    protected override void OnUpgrade() => DynamicVars["Grow"].UpgradeValueBy(1m);
}

/// <summary>已回旋：0费-普通-技能。（保留。）反转你的考子/反踩。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBoomerang")]
public sealed class Boomerang : PlaceholderArtCard, IHypeCard
{
    public Boomerang() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromKeyword(KaoziKeyword.Value),
        HoverTipFactory.FromKeyword(AntiStompKeyword.Value),
    ];

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => HypeSystem.InvertPolarity(ctx, play.Player, this);

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}

/// <summary>回交：2费-普通-技能。获得【7】（12）点格挡，反踩3。选择栽培区一张牌，为栽培产物附魔：回交种。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBackcross")]
public sealed class Backcross : PlaceholderArtCard, IHypeCard
{
    public Backcross() : base(2, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(7m, ValueProp.Move),
        new PowerVar<FusionAntiStompPower>(3m),
    ];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        HoverTipFactory.FromEnchantment<FusionBackcrossHybrid>(1)
            .Concat([
                HoverTipFactory.FromKeyword(AntiStompKeyword.Value),
                CultivateTips.Cultivate,
                CultivateTips.Parent,
            ]);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["FusionAntiStompPower"].BaseValue, this);

        var planting = await CultivateSystem.SelectEnchantablePlanting(
            ctx, play.Player, "VIRIDIS_CARD_FUSION_BACKCROSS_PROMPT");
        if (planting is null)
            return;

        CultivateSystem.ApplyEnchantmentToPlanting(
            play.Player,
            planting,
            PendingEnchantmentSpec.From<FusionBackcrossHybrid>(1m, planting.SourceId, planting.SourceUpgraded));
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(5m);
}

/// <summary>嫁接：2费-罕见-技能。获得9点格挡。选择栽培区一张牌，为栽培产物附魔：嵌合体。并选择【1】（2）张手牌消耗作为嫁接对象。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionGrafting")]
public sealed class Grafting : PlaceholderArtCard
{
    public Grafting() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(9m, ValueProp.Move),
        new IntVar("Count", 1m),
    ];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        HoverTipFactory.FromEnchantment<FusionGraftChimera>(1)
            .Concat([CultivateTips.Cultivate, HoverTipFactory.FromKeyword(CardKeyword.Exhaust)]);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);

        if (CultivateSystem.EnchantablePileCount(play.Player) <= 0)
            return;

        var hand = play.Player.PlayerCombatState?.Hand;
        int otherCount = hand?.Cards.Count(c => c != this) ?? 0;
        if (otherCount <= 0)
            return;

        var planting = await CultivateSystem.SelectEnchantablePlanting(
            ctx, play.Player, "VIRIDIS_CARD_FUSION_GRAFTING_CULTIVATE_PROMPT");
        if (planting is null)
            return;

        int pick = Math.Min((int)DynamicVars["Count"].BaseValue, otherCount);
        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_GRAFTING_HAND_PROMPT"), pick, pick)
        {
            Cancelable = false,
            RequireManualConfirmation = pick > 1
        };
        var selected = (await CardSelectCmd.FromHand(ctx, play.Player, prefs, c => c != this, this))?.ToList() ?? [];
        if (selected.Count == 0)
            return;

        var linked = selected.Select(c => (c.Id, c.IsUpgraded)).ToList();
        foreach (var sacrifice in selected)
            await CardCmd.Exhaust(ctx, sacrifice);

        CultivateSystem.ApplyEnchantmentToPlanting(
            play.Player,
            planting,
            PendingEnchantmentSpec.From<FusionGraftChimera>(1m, linkedCards: linked));
    }

    protected override void OnUpgrade() => DynamicVars["Count"].UpgradeValueBy(1m);
}
