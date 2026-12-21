using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

/// <summary>羽啾冷漠：1费-普通-技能。获得【6】（9）点格挡。选择弃牌堆一张牌栽培。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionFeatherChirpCold")]
public sealed class FeatherChirpCold : PlaceholderArtCard
{
    public FeatherChirpCold() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(6m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await CultivateSystem.CultivateFromDiscardPile(ctx, play.Player, this);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3m);
}

/// <summary>无穷无尽的卫！：1费-罕见-技能。获得7【10】点拉伸。栽培1张手牌。下个回合开始时，这张牌返回你的手牌。</summary>

public sealed class FusionDormantEndlessGuard : PlaceholderArtCard
{
    public FusionDormantEndlessGuard() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Harvest,
        HoverTipFactory.FromPower<StretchPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<StretchPower>(7m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<StretchPower>(ctx, play, play.Player.Creature, DynamicVars["StretchPower"].BaseValue);
        await CultivateSystem.CultivateFromHand(ctx, play.Player, this);

        var creature = play.Player.Creature;
        var power = creature.GetPower<FusionReturnCardNextTurnPower>();
        if (power is null)
        {
            await PowerCmd.Apply<FusionReturnCardNextTurnPower>(ctx, creature, 1m, creature, this, silent: true);
            power = creature.GetPower<FusionReturnCardNextTurnPower>();
        }

        if (power is not null && !power.Cards.Contains(this))
            power.Cards.Add(this);
    }

    protected override void OnUpgrade() => DynamicVars["StretchPower"].UpgradeValueBy(3m);
}

/// <summary>绝泪之物（“蕨类植物”谐音）：1费-稀有-能力。打出与栽入：在你的回合开始时，获得【1】（2）层反踩。定向收获看着像某种竹芋。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionPteridophyteTears")]
public sealed class PteridophyteTears : PlaceholderArtCard
{
    public PteridophyteTears() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    public override ModelId? TargetedHarvestCardId => ModelDb.Card<LooksLikeCalathea>().Id;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionAntiStompPower>(),
        CultivateTips.TargetedHarvest,
        HoverTipFactory.FromCard<LooksLikeCalathea>(IsUpgraded),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<FusionPteridophyteTearsPower>(1m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionPteridophyteTearsPower>(ctx, play, play.Player.Creature, DynamicVars["FusionPteridophyteTearsPower"].BaseValue);

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player)
        => await PowerCmd.Apply<FusionPteridophyteTearsPower>(ctx, player.Creature, DynamicVars["FusionPteridophyteTearsPower"].BaseValue, player.Creature, this);

    protected override void OnUpgrade() => DynamicVars["FusionPteridophyteTearsPower"].UpgradeValueBy(1m);
}

/// <summary>看着像某种竹芋：1费-先古-能力。处于黑听姿态时，攻击伤害翻倍，视为同时处于lv4考子姿态和lv4黑子姿态。打出与栽入：失去所有考子和反踩，【并回复等量生命】（并获得等量再生）。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLooksLikeCalathea")]
public sealed class LooksLikeCalathea : AncientPlaceholderArtCard
{
    public LooksLikeCalathea() : base(1, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => IsUpgraded
        ?
        [
            HoverTipFactory.FromPower<RegenPower>(),
            HoverTipFactory.FromKeyword(LurkingStanceKeyword.Value),
            HoverTipFactory.FromKeyword(KaoziStanceKeyword.Value),
            HoverTipFactory.FromKeyword(HaterStanceKeyword.Value),
        ]
        :
        [
            HoverTipFactory.FromKeyword(LurkingStanceKeyword.Value),
            HoverTipFactory.FromKeyword(KaoziStanceKeyword.Value),
            HoverTipFactory.FromKeyword(HaterStanceKeyword.Value),
        ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<FusionLooksLikeCalatheaPower>(ctx, play, play.Player.Creature, 1m);
        await ClearAndReward(ctx, play.Player);
    }

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player)
        => await ClearAndReward(ctx, player);

    private async Task ClearAndReward(PlayerChoiceContext ctx, Player player)
    {
        int removed = await HypeSystem.ClearPolarity(ctx, player);
        if (removed <= 0)
            return;

        if (IsUpgraded)
            await PowerCmd.Apply<RegenPower>(ctx, player.Creature, removed, player.Creature, this);
        else
            await CreatureCmd.Heal(player.Creature, removed);
    }
}

/// <summary>工作量不饱和。栽培其余手牌和此牌的复制品，再抽2张。不能栽培时仍抽牌。升级后保留。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionUnderworked")]
public sealed class Underworked : PlaceholderArtCard
{
    public Underworked() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Exhaust);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (CultivateFlags.CanCultivate(play.Player))
            await CultivateHandAndCopy(ctx, play);

        await CardPileCmd.Draw(ctx, 2m, play.Player);
    }

    private async Task CultivateHandAndCopy(PlayerChoiceContext ctx, CardPlay play)
    {
        var hand = play.Player.PlayerCombatState?.Hand;
        CardModel? kept = null;

        if (hand is not null && hand.Cards.Count > 0)
        {
            var candidates = hand.Cards.ToList();
            if (candidates.Count == 1)
            {
                kept = candidates[0];
            }
            else
            {
                var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_KEEP_HAND_PROMPT"), 1)
                {
                    Cancelable = false,
                    RequireManualConfirmation = false
                };
                var selected = await CardSelectCmd.FromHand(ctx, play.Player, prefs, c => candidates.Contains(c), this);
                kept = selected.FirstOrDefault();
            }

            foreach (var card in candidates)
            {
                if (!ReferenceEquals(card, kept) && card.Pile is { IsCombatPile: true })
                    await CultivateSystem.Cultivate(ctx, play.Player, card);
            }
        }

        await CultivateSystem.CultivateCopy(ctx, play.Player, this);
    }

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}

/// <summary>去雄蕊：1费-罕见-攻击。使栽培库的一半(向上取整)枯萎，每张枯萎的牌造成【9】（12）点伤害。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionEmasculate")]
public sealed class Emasculate : PlaceholderArtCard
{
    public Emasculate() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<StrengthPower>(),
        CultivateTips.Wither,
        CultivateTips.Cultivate,
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(9m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int pile = CultivateSystem.PileCount(play.Player);
        int toWither = (pile + 1) / 2;
        if (toWither <= 0)
            return;

        if (!await CultivateSystem.WitherExact(ctx, play.Player, toWither))
            return;

        await Apply<StrengthPower>(ctx, play, play.Player.Creature, 2m * toWither);
        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue, toWither);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

/// <summary>琵琶曲：2费-罕见-技能。枯萎1张牌以获得【15】（20）格挡。在本回合将你格挡掉的伤害反弹给攻击者。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionPipaMelody")]
public sealed class PipaMelody : PlaceholderArtCard
{
    public PipaMelody() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.WitherXTo,
        CultivateTips.Cultivate,
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(15m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (await CultivateSystem.WitherExact(ctx, play.Player, 1))
            await Block(ctx, play, DynamicVars.Block.BaseValue);

        await Apply<FusionPipaMelodyPower>(ctx, play, play.Player.Creature, 1m);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(5m);
}

/// <summary>体操服蛤蟆：2费-普通-技能。造成15点伤害。枯萎1以将一张耗能减【1】（2）的女仆装蟑螂加入手牌。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionGymSuitToad")]
public sealed class GymSuitToad : PlaceholderArtCard
{
    public GymSuitToad() : base(2, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.WitherXTo,
        HoverTipFactory.FromCard<MaidCockroach>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(15m, ValueProp.Move),
        new IntVar("Discount", 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);

        if (!await CultivateSystem.WitherExact(ctx, play.Player, 1))
            return;

        var combat = play.Player.Creature.CombatState;
        if (combat is null)
            return;

        var generated = combat.CreateCard<MaidCockroach>(play.Player);
        int discount = (int)DynamicVars["Discount"].BaseValue;
        generated.EnergyCost.SetThisCombat(Math.Max(0, generated.EnergyCost.Canonical - discount), reduceOnly: true);

        var hand = play.Player.PlayerCombatState?.Hand;
        var dest = hand is not null && hand.Cards.Count < CardPile.MaxCardsInHand
            ? PileType.Hand
            : PileType.Discard;

        await CardPileCmd.AddGeneratedCardToCombat(generated, dest, play.Player);
    }

    protected override void OnUpgrade() => DynamicVars["Discount"].UpgradeValueBy(1m);
}

/// <summary>女仆装蟑螂：2费-普通-技能。获得12点格挡。枯萎1以将一张耗能减【1】（2）的体操服蛤蟆加入手牌。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMaidCockroach")]
public sealed class MaidCockroach : PlaceholderArtCard
{
    public MaidCockroach() : base(2, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.WitherXTo,
        HoverTipFactory.FromCard<GymSuitToad>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(12m, ValueProp.Move),
        new IntVar("Discount", 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);

        if (!await CultivateSystem.WitherExact(ctx, play.Player, 1))
            return;

        var combat = play.Player.Creature.CombatState;
        if (combat is null)
            return;

        var generated = combat.CreateCard<GymSuitToad>(play.Player);
        int discount = (int)DynamicVars["Discount"].BaseValue;
        generated.EnergyCost.SetThisCombat(Math.Max(0, generated.EnergyCost.Canonical - discount), reduceOnly: true);

        var hand = play.Player.PlayerCombatState?.Hand;
        var dest = hand is not null && hand.Cards.Count < CardPile.MaxCardsInHand
            ? PileType.Hand
            : PileType.Discard;

        await CardPileCmd.AddGeneratedCardToCombat(generated, dest, play.Player);
    }

    protected override void OnUpgrade() => DynamicVars["Discount"].UpgradeValueBy(1m);
}

/// <summary>雪梨骑士（“学历歧视”谐音）。随机攻击2（3）次，每层反踩额外攻击1次。每次基础伤害为反踩层数与栽培区牌数之和。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionDegreeSnob")]
public sealed class DegreeSnob : PlaceholderArtCard
{
    public DegreeSnob() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.RandomEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { AntiStompKeyword.Value };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [CultivateTips.Cultivate];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(0m),
        new ExtraDamageVar(1m),
        new CalculatedDamageVar(ValueProp.Move)
            .WithMultiplier((card, _) => card.Owner is { } player
                ? HypeSystem.AntiStompStacks(player) + CultivateSystem.PileCount(player)
                : 0),
        new IntVar("Hits", 2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var state = play.Player.Creature.CombatState;
        if (state is null)
            return;

        int hits = (int)DynamicVars["Hits"].BaseValue;
        hits += HypeSystem.AntiStompStacks(play.Player);
        await DamageCmd.Attack(DynamicVars.CalculatedDamage)
            .WithHitCount(hits)
            .FromCard(this, play)
            .TargetingRandomOpponents(state)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(ctx);
    }

    protected override void OnUpgrade() => DynamicVars["Hits"].UpgradeValueBy(1m);
}

/// <summary>得意的农村入：【1】（0）费-稀有-能力。每当你切换姿态，栽培1。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSmugVillager")]
public sealed class SmugVillager : PlaceholderArtCard
{
    public SmugVillager() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Harvest,
        HoverTipFactory.FromKeyword(KaoziStanceKeyword.Value),
        HoverTipFactory.FromKeyword(HaterStanceKeyword.Value),
        HoverTipFactory.FromKeyword(LurkingStanceKeyword.Value),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionSmugVillagerPower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

/// <summary>人呢。。。：0费-罕见-技能。抽【2】（3）张牌，栽培其中耗能最高者。将一张笨拙置于抽牌堆顶。</summary>

public sealed class FusionDormantWhereIsEveryone : PlaceholderArtCard
{
    public FusionDormantWhereIsEveryone() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Harvest,
        HoverTipFactory.FromCard<Clumsy>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new CardsVar(2)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var drawn = (await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, play.Player))
            .Where(c => c.Pile is { IsCombatPile: true })
            .ToList();

        if (drawn.Count > 0)
        {
            var highest = drawn
                .OrderByDescending(c => c.EnergyCost.CostsX ? int.MaxValue : c.EnergyCost.GetResolved())
                .First();
            await CultivateSystem.Cultivate(ctx, play.Player, highest);
        }

        var combat = play.Player.Creature.CombatState;
        if (combat is not null)
        {
            var clumsy = combat.CreateCard<Clumsy>(play.Player);
            await CardPileCmd.AddGeneratedCardToCombat(clumsy, PileType.Draw, play.Player, CardPilePosition.Top);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

/// <summary>纪录片已报备：3费-普通-技能。打出后和下2回合开始时，获得【15】（19）点格挡。将一张红sc放入抽牌堆。</summary>

public sealed class FusionDormantDocumentaryFiled : PlaceholderArtCard
{
    public FusionDormantDocumentaryFiled() : base(3, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<RedSuperChat>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(15m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        decimal block = DynamicVars.Block.BaseValue;
        await Block(ctx, play, block);

        var creature = play.Player.Creature;
        var power = creature.GetPower<FusionDocumentaryFiledPower>();
        if (power is null)
        {
            await Apply<FusionDocumentaryFiledPower>(ctx, play, creature, 2m);
            power = creature.GetPower<FusionDocumentaryFiledPower>();
        }
        power?.AddSchedule(2, block);

        var combat = creature.CombatState;
        if (combat is not null)
        {
            var redSc = combat.CreateCard<RedSuperChat>(play.Player);
            await CardPileCmd.AddGeneratedCardToCombat(redSc, PileType.Draw, play.Player, CardPilePosition.Random);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4m);
}

/// <summary>红sc：衍生-状态。不能被打出。在手牌中时，你不能获得同接。</summary>
[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionRedSuperChat")]
public sealed class RedSuperChat : PlaceholderArtCard, IHypeCard
{
    public RedSuperChat() : base(-1, CardType.Status, CardRarity.Status, TargetType.None) { }

    public override bool CanBeGeneratedInCombat => false;

    public override int MaxUpgradeLevel => 0;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Unplayable,
        ViewerCountKeyword.Value
    };
}

/// <summary>永久下放！：1费-普通-攻击。对所有敌人造成【8】（11）点伤害。选择栽培牌库中一张牌的剩余回合改为99。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionPermanentDemotion")]
public sealed class PermanentDemotion : PlaceholderArtCard
{
    public PermanentDemotion() : base(1, CardType.Attack, CardRarity.Common, TargetType.AllEnemies) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [CultivateTips.Cultivate];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(8m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await HitAll(ctx, play, DynamicVars.Damage.BaseValue);

        if (play.Player.Creature.CombatState?.HittableEnemies.Count == 0)
            return;

        var planting = await CultivateSystem.SelectPlanting(ctx, play.Player, "VIRIDIS_CARD_FUSION_DEMOTE_CULTIVATE_PROMPT");
        if (planting is not null && !planting.Permanent)
        {
            planting.TurnsLeft = 99;
            CultivatePileUI.Refresh(play.Player);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

/// <summary>人怎么这么坏：2费-罕见-技能。（栽培2。）选择栽培库中任意张牌，向栽培库中添加它们栽培计时+1回合的复制品，并获得等量反踩和格挡。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionHowCouldPeopleBeSoMean")]
public sealed class HowCouldPeopleBeSoMean : PlaceholderArtCard
{
    public HowCouldPeopleBeSoMean() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { AntiStompKeyword.Value };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Cultivate,
        CultivateTips.Harvest,
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (IsUpgraded)
            await CultivateSystem.CultivateMultiple(ctx, play.Player, this, 2);

        var selected = await CultivateSystem.SelectPlantingsAny(ctx, play.Player, "VIRIDIS_CARD_FUSION_DUPLICATE_CULTIVATE_PROMPT");
        int count = CultivateSystem.DuplicatePlantings(play.Player, selected, extraTurns: 1);
        if (count > 0)
        {
            await HypeSystem.GainAntiStomp(ctx, play.Player, count, this);
            // One Block gain per duplicate, as on the other per-card effects.
            for (int i = 0; i < count; i++)
                await Block(ctx, play, 1m);
        }
    }
}
