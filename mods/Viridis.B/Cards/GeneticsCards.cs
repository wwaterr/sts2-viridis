using System.Linq;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Enchantments;
using Viridis.Hype;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

/// <summary>复读名言：1费/罕见/技能。打出上一回合最后打出的牌。黑子姿态：下回合开始时，再打出一次该牌。【消耗。】</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class RepeatQuote : PlaceholderArtCard, IHypeCard
{
    public RepeatQuote() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CardKeyword.Exhaust, HaterStanceKeyword.Value];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var combat = play.Player.Creature?.CombatState;
        if (combat is null || combat.RoundNumber <= 1)
            return;

        var history = CombatManager.Instance.History;
        var lastCard = history.CardPlaysFinished
            .Where(e => e.HappenedLastPlayerTurn(play.Player) && e.CardPlay.Player == play.Player && e.CardPlay.Card is not RepeatQuote)
            .LastOrDefault()?.CardPlay.Card
            ?? history.CardPlaysStarted
                .Where(e => e.HappenedLastPlayerTurn(play.Player) && e.CardPlay.Player == play.Player && e.CardPlay.Card is not RepeatQuote)
                .LastOrDefault()?.CardPlay.Card;

        if (lastCard is null)
            return;

        var canonical = ModelDb.GetByIdOrNull<CardModel>(lastCard.Id) ?? lastCard.CanonicalInstance;
        if (canonical is null)
            return;

        bool wasUpgraded = lastCard.IsUpgraded;
        var copy = combat.CreateCard(canonical, play.Player);
        if (wasUpgraded && copy.IsUpgradable)
            CardCmd.Upgrade(copy, CardPreviewStyle.None);

        await CardCmd.AutoPlay(ctx, copy, null);

        if (HypeSystem.IsInHaterStance(play.Player) && play.Player.Creature is { } creature)
        {
            var power = await PowerCmd.Apply<RepeatQuoteNextTurnPower>(
                ctx, creature, 1m, creature, this, silent: true);
            power?.Pending.Add((lastCard.Id, wasUpgraded));
        }
    }

    protected override void OnUpgrade() => RemoveKeyword(CardKeyword.Exhaust);
}

/// <summary>筋肉枼绿素：3费/稀有/能力。（保留。）获得等于你本场战斗收获牌总数的力量。黑子姿态：再获得一次。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class MuscleChlorophyll : PlaceholderArtCard, IHypeCard
{
    public MuscleChlorophyll() : base(3, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => [HaterStanceKeyword.Value];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [CultivateTips.Harvest, HoverTipFactory.FromPower<StrengthPower>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var creature = play.Player.Creature;
        int count = creature?.GetPower<CultivateFieldPower>()?.HarvestCount ?? 0;
        if (creature is null || count <= 0)
            return;

        await Apply<StrengthPower>(ctx, play, creature, count);
        if (HypeSystem.IsInHaterStance(play.Player))
            await Apply<StrengthPower>(ctx, play, creature, count);
    }

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}

/// <summary>大睡理论：0费/罕见/技能。获得【2】（3）能量。下一回合开始时，打出一张厕纸（+），在手牌中加入一张忘记浇水！。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class BigSleepTheory : PlaceholderArtCard
{
    public BigSleepTheory() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new EnergyVar(2)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromCard(ModelDb.Card<ToiletPaper>(), IsUpgraded),
        HoverTipFactory.FromCard<ForgotToWater>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Energy(ctx, play, (int)DynamicVars.Energy.BaseValue);

        var power = await PowerCmd.Apply<BigSleepNextTurnPower>(
            ctx, play.Player.Creature, 1m, play.Player.Creature, this, silent: true);
        power?.PendingUpgraded.Add(IsUpgraded);
    }

    protected override void OnUpgrade() => DynamicVars.Energy.UpgradeValueBy(1m);
}

/// <summary>忘记浇水！：1费/衍生/状态。保留。消耗。在手牌中时，你每次收获牌时，改为枯萎并获得2反踩。</summary>
[RegisterCard(typeof(TokenCardPool))]
public sealed class ForgotToWater : PlaceholderArtCard, IHarvestWitherInterceptor, IHypeCard
{
    public ForgotToWater() : base(1, CardType.Status, CardRarity.Token, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CardKeyword.Retain, CardKeyword.Exhaust, AntiStompKeyword.Value];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [CultivateTips.Harvest, CultivateTips.Wither];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new PowerVar<AntiStompPower>(2m)];

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) => Task.CompletedTask;
}

/// <summary>嫁接：2费/普通/技能。选择栽培区一张牌，为其栽培产物附魔：嫁接嵌合体。并选择【1】（2）张手牌消耗以作为其嫁接对象。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class Grafting : PlaceholderArtCard
{
    public Grafting() : base(2, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar("Count", 1m)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HoverTipFactory.FromEnchantment<GraftChimera>(1).Append(CultivateTips.Cultivate);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (CultivateSystem.NonPermanentPileCount(play.Player) <= 0)
            return;

        var hand = play.Player.PlayerCombatState?.Hand;
        int otherCount = hand?.Cards.Count(c => c != this) ?? 0;
        if (otherCount <= 0)
            return;

        var planting = await CultivateSystem.SelectNonPermanentPlanting(
            ctx, play.Player, "VIRIDIS_CARD_GRAFTING_CULTIVATE_PROMPT");
        if (planting is null)
            return;

        int pick = Math.Min((int)DynamicVars["Count"].BaseValue, otherCount);
        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_GRAFTING_HAND_PROMPT"), pick, pick)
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

        CultivateSystem.SetPendingEnchantment(
            planting,
            PendingEnchantmentSpec.From<GraftChimera>(1m, linkedCards: linked));
        CultivatePileUI.Refresh(play.Player);
    }

    protected override void OnUpgrade() => DynamicVars["Count"].UpgradeValueBy(1m);
}

/// <summary>自交：2费/普通/攻击。造成【7】（12）点伤害。选择栽培区一张牌，为其栽培产物附魔：涡旋。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class Selfing : PlaceholderArtCard
{
    public Selfing() : base(2, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(7m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HoverTipFactory.FromEnchantment<Spiral>(1).Append(CultivateTips.Cultivate);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);

        var planting = await CultivateSystem.SelectNonPermanentPlanting(
            ctx, play.Player, "VIRIDIS_CARD_SELFING_PROMPT");
        if (planting is null)
            return;

        CultivateSystem.SetPendingEnchantment(planting, PendingEnchantmentSpec.From<Spiral>(1m));
        CultivatePileUI.Refresh(play.Player);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(5m);
}

/// <summary>表观遗传：3费/普通/攻击。造成15点伤害。本回合内所有收获的牌首次打出耗能变为0。生长【1】（2）。</summary>
[RegisterCard(typeof(ViridisCardPool))]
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
        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);

        if (play.Player.Creature?.GetPower<CultivateFieldPower>() is { } field)
        {
            foreach (var harvested in field.HarvestedThisTurn)
            {
                if (!harvested.EnergyCost.CostsX)
                    harvested.EnergyCost.SetUntilPlayed(0, reduceOnly: true);
            }
        }

        if (play.Player.Creature is { } creature)
            await Apply<EpigeneticsPower>(ctx, play, creature, 1m);
        await CultivateSystem.Grow(ctx, play.Player, (int)DynamicVars["Grow"].BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars["Grow"].UpgradeValueBy(1m);
}

/// <summary>诱变：3费/罕见/攻击。随机造成【4】（6）点伤害，重复次数等于栽培区牌数。所有尚无附魔的栽培产物获得随机白名单附魔。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class Mutagenesis : PlaceholderArtCard
{
    public Mutagenesis() : base(3, CardType.Attack, CardRarity.Uncommon, TargetType.RandomEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(4m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [CultivateTips.Cultivate];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int hits = CultivateSystem.PileCount(play.Player);
        if (hits > 0 && CombatState is { } state)
        {
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                .WithHitCount(hits)
                .FromCard(this, play)
                .TargetingRandomOpponents(state)
                .WithHitFx("vfx/vfx_attack_slash")
                .Execute(ctx);
        }

        foreach (var p in CultivateSystem.GetNonPermanentPlantings(play.Player))
        {
            if (p.PendingEnchantment is not null)
                continue;

            if (p.PredeterminedProductId is null)
                CultivateSystem.PredetermineProduct(p, play.Player);

            if (p.PredeterminedProductId is not { } productId)
                continue;

            var product = ModelDb.GetByIdOrNull<CardModel>(productId);
            if (product is null)
                continue;

            if (MutagenesisPool.Roll(product) is { } spec)
                CultivateSystem.SetPendingEnchantment(p, spec);
        }

        CultivatePileUI.Refresh(play.Player);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

/// <summary>回交：2费/普通/技能。获得【5】（9）点格挡和3点反踩。选择栽培区一张牌，为其栽培产物附魔：回交种。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class Backcross : PlaceholderArtCard, IHypeCard
{
    public Backcross() : base(2, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [AntiStompKeyword.Value];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(5m, ValueProp.Move),
        new PowerVar<AntiStompPower>(3m),
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HoverTipFactory.FromEnchantment<BackcrossHybrid>(1)
            .Concat([CultivateTips.Cultivate, CultivateTips.Parent]);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["AntiStompPower"].BaseValue, this);

        var planting = await CultivateSystem.SelectNonPermanentPlanting(
            ctx, play.Player, "VIRIDIS_CARD_BACKCROSS_PROMPT");
        if (planting is null)
            return;

        CultivateSystem.SetPendingEnchantment(
            planting,
            PendingEnchantmentSpec.From<BackcrossHybrid>(1m, planting.SourceId, planting.Upgraded));
        CultivatePileUI.Refresh(play.Player);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4m);
}

/// <summary>芸香科大乱斗：3费/罕见/攻击。选择栽培区最多【3】（4）张牌，变化为稀有度高1级的随机本职业牌，继承收获期。每少选1张，随机造成9点伤害1次。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class RutaceaeBrawl : PlaceholderArtCard
{
    public RutaceaeBrawl() : base(3, CardType.Attack, CardRarity.Uncommon, TargetType.RandomEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(9m, ValueProp.Move),
        new IntVar("MaxSelect", 3m),
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [CultivateTips.Cultivate];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int maxSelect = (int)DynamicVars["MaxSelect"].BaseValue;
        var selected = await CultivateSystem.SelectUpToNonPermanentPlantings(
            ctx, play.Player, "VIRIDIS_CARD_RUTACEAE_BRAWL_PROMPT", maxSelect);

        foreach (var p in selected)
            CultivateSystem.TransformPlantingToNextRarity(play.Player, p);

        int missing = Math.Max(0, maxSelect - selected.Count);
        if (missing > 0 && CombatState is { } state)
        {
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                .WithHitCount(missing)
                .FromCard(this, play)
                .TargetingRandomOpponents(state)
                .WithHitFx("vfx/vfx_attack_slash")
                .Execute(ctx);
        }
    }

    protected override void OnUpgrade() => DynamicVars["MaxSelect"].UpgradeValueBy(1m);
}

/// <summary>小女孩月季：X费/先古/攻击。造成等同于同接的伤害X（+1）次。获得X点能量。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class LittleGirlRose : AncientPlaceholderArtCard, IHypeCard
{
    public LittleGirlRose() : base(0, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    protected override bool HasEnergyCostX => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [ViewerCountKeyword.Value];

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
        if (hits > 0 && play.Target is not null)
        {
            await DamageCmd.Attack(DynamicVars.CalculatedDamage)
                .WithHitCount(hits)
                .FromCard(this, play)
                .Targeting(play.Target)
                .Execute(ctx);
        }

        if (x > 0)
            await Energy(ctx, play, x);
    }
}

/// <summary>二球悬铃木：1费/先古/攻击。造成等同于当前生效的极性层数的伤害【2】（3）次，获得等同于同接的格挡。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class LondonPlane : AncientPlaceholderArtCard, IHypeCard
{
    public LondonPlane() : base(1, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [KaoziKeyword.Value, AntiStompKeyword.Value, ViewerCountKeyword.Value];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(0m),
        new ExtraDamageVar(1m),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier((card, _) => Math.Abs(HypeSystem.NetPolarity(card.Owner))),
        new CalculationExtraVar(1m),
        new CalculatedBlockVar(ValueProp.Move).WithMultiplier((card, _) => HypeSystem.GetAmount(card.Owner)),
        new IntVar("Hits", 2m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is not null)
        {
            await DamageCmd.Attack(DynamicVars.CalculatedDamage)
                .WithHitCount((int)DynamicVars["Hits"].BaseValue)
                .FromCard(this, play)
                .Targeting(play.Target)
                .Execute(ctx);
        }

        await Block(ctx, play, DynamicVars.CalculatedBlock.Calculate(play.Target));
    }

    protected override void OnUpgrade() => DynamicVars["Hits"].UpgradeValueBy(1m);
}
