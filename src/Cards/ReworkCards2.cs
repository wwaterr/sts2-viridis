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

/// <summary>得意的农村入：【1】（0）费-稀有-能力。每回合首次收获后栽培一张手牌。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSmugVillager")]
public sealed class SmugVillager : PlaceholderArtCard
{
    public SmugVillager() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Harvest,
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

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionDocumentaryFiled")]
public sealed class DocumentaryFiled : PlaceholderArtCard
{
    public DocumentaryFiled() : base(3, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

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

    public override Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (card == this)
            HypeSystem.ConsumeViewer(Owner);
        return Task.CompletedTask;
    }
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
