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
[RegisterCard(typeof(ViridisCardPool))]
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
[RegisterCard(typeof(ViridisCardPool))]
public sealed class EndlessGuard : PlaceholderArtCard
{
    public EndlessGuard() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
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
        var power = creature.GetPower<ReturnCardNextTurnPower>();
        if (power is null)
        {
            await PowerCmd.Apply<ReturnCardNextTurnPower>(ctx, creature, 1m, creature, this, silent: true);
            power = creature.GetPower<ReturnCardNextTurnPower>();
        }

        if (power is not null && !power.Cards.Contains(this))
            power.Cards.Add(this);
    }

    protected override void OnUpgrade() => DynamicVars["StretchPower"].UpgradeValueBy(3m);
}

/// <summary>绝泪之物（“蕨类植物”谐音）：1费-稀有-能力。打出与栽入：在你的回合开始时，获得【1】（2）层反踩。定向收获看着像某种竹芋。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class PteridophyteTears : PlaceholderArtCard
{
    public PteridophyteTears() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    public override ModelId? TargetedHarvestCardId => ModelDb.Card<LooksLikeCalathea>().Id;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<AntiStompPower>(),
        CultivateTips.TargetedHarvest,
        HoverTipFactory.FromCard<LooksLikeCalathea>(IsUpgraded),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<PteridophyteTearsPower>(2m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<PteridophyteTearsPower>(ctx, play, play.Player.Creature, DynamicVars["PteridophyteTearsPower"].BaseValue);

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player)
        => await PowerCmd.Apply<PteridophyteTearsPower>(ctx, player.Creature, DynamicVars["PteridophyteTearsPower"].BaseValue, player.Creature, this);

    protected override void OnUpgrade() => DynamicVars["PteridophyteTearsPower"].UpgradeValueBy(1m);
}

/// <summary>看着像某种竹芋：1费-先古-能力。处于黑听姿态时，攻击伤害翻倍，视为同时处于lv4考子姿态和lv4黑子姿态。打出与栽入：失去所有考子和反踩，【并回复等量生命】（并获得等量再生）。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class LooksLikeCalathea : AncientPlaceholderArtCard
{
    public LooksLikeCalathea() : base(1, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => IsUpgraded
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
        await Apply<LooksLikeCalatheaPower>(ctx, play, play.Player.Creature, 1m);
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

/// <summary>工作量不饱和：2费-普通-技能。（栽培本牌。）选择1张手牌，栽培其余全部手牌。每因此栽培1张牌，获得3点格挡和1层反踩。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class Underworked : PlaceholderArtCard
{
    public Underworked() : base(2, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override bool ShowsCultivateKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Exhaust).Append(AntiStompKeyword.Value);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(3m, ValueProp.Move),
        new PowerVar<AntiStompPower>(1m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (!CultivateFlags.CanCultivate(play.Player))
            return;

        int cultivatedCount = 0;

        if (IsUpgraded && await CultivateSystem.CultivateCopy(ctx, play.Player, this))
            cultivatedCount++;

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
                var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_KEEP_HAND_PROMPT"), 1)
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
                {
                    await CultivateSystem.Cultivate(ctx, play.Player, card);
                    cultivatedCount++;
                }
            }
        }

        if (cultivatedCount > 0)
        {
            for (int i = 0; i < cultivatedCount; i++)
                await Block(ctx, play, DynamicVars.Block.BaseValue);

            await HypeSystem.GainAntiStomp(
                ctx,
                play.Player,
                cultivatedCount * (int)DynamicVars["AntiStompPower"].BaseValue,
                this);
        }
    }

    protected override void OnUpgrade() { }
}

/// <summary>去雄蕊：1费-罕见-攻击。使栽培区的一半(向上取整)枯萎，每张枯萎的牌对所有敌人造成【9】（12）点伤害。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class Emasculate : PlaceholderArtCard
{
    public Emasculate() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies) { }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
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

        await HitAll(ctx, play, DynamicVars.Damage.BaseValue, toWither);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

/// <summary>琵琶曲：1费-罕见-技能。枯萎1张牌以：获得【15】（20）格挡、在本回合将你格挡掉的伤害反弹给攻击者。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class PipaMelody : PlaceholderArtCard
{
    public PipaMelody() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        CultivateTips.WitherXTo,
        CultivateTips.Cultivate,
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(15m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (await CultivateSystem.WitherExact(ctx, play.Player, 1))
        {
            await Block(ctx, play, DynamicVars.Block.BaseValue);
            await Apply<PipaMelodyPower>(ctx, play, play.Player.Creature, 1m);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(5m);
}

/// <summary>体操服蛤蟆：2费-普通-攻击。造成18点伤害。枯萎1以将一张耗能减【1】（2）的女仆装蟑螂加入手牌。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class GymSuitToad : PlaceholderArtCard
{
    public GymSuitToad() : base(2, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        CultivateTips.WitherXTo,
        HoverTipFactory.FromCard<MaidCockroach>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(18m, ValueProp.Move),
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

/// <summary>女仆装蟑螂：2费-普通-技能。获得15点格挡。枯萎1以将一张耗能减【1】（2）的体操服蛤蟆加入手牌。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class MaidCockroach : PlaceholderArtCard
{
    public MaidCockroach() : base(2, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        CultivateTips.WitherXTo,
        HoverTipFactory.FromCard<GymSuitToad>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(15m, ValueProp.Move),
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

/// <summary>雪梨骑士（“学历歧视”谐音）：2费-罕见-攻击。随机造成伤害【3】（4）次，每次伤害等于你的反踩层数与栽培库牌数之和。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class DegreeSnob : PlaceholderArtCard
{
    public DegreeSnob() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.RandomEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { AntiStompKeyword.Value };

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [CultivateTips.Cultivate];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(0m),
        new ExtraDamageVar(1m),
        new CalculatedDamageVar(ValueProp.Move)
            .WithMultiplier((card, _) => HypeSystem.AntiStompStacks(card.Owner) + CultivateSystem.PileCount(card.Owner)),
        new IntVar("Hits", 3m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var state = play.Player.Creature?.CombatState;
        var playerCreature = play.Player.Creature;
        if (state is null || playerCreature is null)
            return;

        int hits = (int)DynamicVars["Hits"].BaseValue;
        for (int i = 0; i < hits; i++)
        {
            await CreatureCmd.Damage(ctx, playerCreature, 1m, ValueProp.Unpowered, playerCreature);
            if (!playerCreature.IsAlive)
                return;
        }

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
[RegisterCard(typeof(ViridisCardPool))]
public sealed class SmugVillager : PlaceholderArtCard
{
    public SmugVillager() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        CultivateTips.Harvest,
        HoverTipFactory.FromKeyword(KaoziStanceKeyword.Value),
        HoverTipFactory.FromKeyword(HaterStanceKeyword.Value),
        HoverTipFactory.FromKeyword(LurkingStanceKeyword.Value),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<SmugVillagerPower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

/// <summary>人呢。。。：0费-罕见-技能。抽【2】（3）张牌，栽培其中耗能最高者。将一张笨拙置于抽牌堆顶。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class WhereIsEveryone : PlaceholderArtCard
{
    public WhereIsEveryone() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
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
[RegisterCard(typeof(ViridisCardPool))]
public sealed class DocumentaryFiled : PlaceholderArtCard
{
    public DocumentaryFiled() : base(3, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromCard<RedSuperChat>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(15m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        decimal block = DynamicVars.Block.BaseValue;
        await Block(ctx, play, block);

        var creature = play.Player.Creature;
        var power = creature.GetPower<DocumentaryFiledPower>();
        if (power is null)
        {
            await Apply<DocumentaryFiledPower>(ctx, play, creature, 2m);
            power = creature.GetPower<DocumentaryFiledPower>();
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
[RegisterCard(typeof(TokenCardPool))]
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
[RegisterCard(typeof(ViridisCardPool))]
public sealed class PermanentDemotion : PlaceholderArtCard
{
    public PermanentDemotion() : base(1, CardType.Attack, CardRarity.Common, TargetType.AllEnemies) { }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [CultivateTips.Cultivate];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new IntVar("SelfDamage", 2m),
        new DamageVar(10m, ValueProp.Move),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var playerCreature = play.Player.Creature;
        if (playerCreature is null)
            return;

        await CreatureCmd.Damage(ctx, playerCreature, DynamicVars["SelfDamage"].BaseValue, ValueProp.Unpowered, playerCreature);
        if (!playerCreature.IsAlive)
            return;

        await HitAll(ctx, play, DynamicVars.Damage.BaseValue);

        if (playerCreature.CombatState?.HittableEnemies.Count == 0)
            return;

        var planting = await CultivateSystem.SelectPlanting(ctx, play.Player, "VIRIDIS_CARD_DEMOTE_CULTIVATE_PROMPT");
        if (planting is not null && !planting.Permanent)
        {
            planting.TurnsLeft = 99;
            CultivatePileUI.Refresh(play.Player);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars["SelfDamage"].UpgradeValueBy(-1m);
        DynamicVars.Damage.UpgradeValueBy(3m);
    }
}

/// <summary>人怎么这么坏：2费-罕见-技能。（栽培2。）选择栽培区中任意张牌，栽培它们的复制品，计时为原牌+1，并获得复制牌数点反踩和格挡。</summary>
[RegisterCard(typeof(ViridisCardPool))]
public sealed class HowCouldPeopleBeSoMean : PlaceholderArtCard
{
    public HowCouldPeopleBeSoMean() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { AntiStompKeyword.Value };

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        CultivateTips.Cultivate,
        CultivateTips.Harvest,
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (IsUpgraded)
            await CultivateSystem.CultivateMultiple(ctx, play.Player, this, 2);

        var selected = await CultivateSystem.SelectPlantingsAny(ctx, play.Player, "VIRIDIS_CARD_DUPLICATE_CULTIVATE_PROMPT");
        int count = CultivateSystem.DuplicatePlantings(play.Player, selected, extraTurns: 1);
        if (count > 0)
        {
            await HypeSystem.GainAntiStomp(ctx, play.Player, count, this);
            await Block(ctx, play, count);
        }
    }
}
