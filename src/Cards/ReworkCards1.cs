using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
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

/// <summary>晚上好！：0费-衍生-技能。获得1能量和2同接。获得【2】（3）层考子。消耗。</summary>
[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionGoodEvening")]
public sealed class GoodEvening : PlaceholderArtCard, IHypeCard
{
    public GoodEvening() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Exhaust,
        ViewerCountKeyword.Value,
        KaoziKeyword.Value
    };

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new EnergyVar(1),
        new IntVar("Viewer", 2m),
        new PowerVar<FusionKaoziPower>(2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Energy(ctx, play, (int)DynamicVars.Energy.BaseValue);
        HypeSystem.Add(play.Player, (int)DynamicVars["Viewer"].BaseValue);
        await HypeSystem.GainKaozi(ctx, play.Player, (int)DynamicVars["FusionKaoziPower"].BaseValue, this);
    }

    protected override void OnUpgrade() => DynamicVars["FusionKaoziPower"].UpgradeValueBy(1m);
}

/// <summary>今日无绿：1费-罕见-攻击。造成【9】（11）点伤害，将抽牌堆中的1张牌变为【厕纸】（厕纸+）。结束你的回合。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionNoGreenToday")]
public sealed class NoGreenToday : PlaceholderArtCard
{
    public NoGreenToday() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(9m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<ToiletPaper>(IsUpgraded),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);

        var drawPile = play.Player.PlayerCombatState?.DrawPile;
        var combat = play.Player.Creature.CombatState;
        if (drawPile is not null && combat is not null && combat.HittableEnemies.Count > 0
            && drawPile.Cards.Any(c => c.IsTransformable))
        {
            var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_TRANSFORM_DRAW_PROMPT"), 1)
            {
                Cancelable = false,
                RequireManualConfirmation = false
            };
            var selected = await CardSelectCmd.FromCombatPile(ctx, drawPile, play.Player, prefs, c => c.IsTransformable);
            var target = selected.FirstOrDefault();
            if (target is not null)
            {
                var replacement = combat.CreateCard<ToiletPaper>(play.Player);
                if (IsUpgraded)
                    CardCmd.Upgrade(replacement, CardPreviewStyle.None);
                await CardCmd.Transform(target, replacement, CardPreviewStyle.None);
            }
        }

        PlayerCmd.EndTurn(play.Player, canBackOut: false);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

/// <summary>林黛绿：0费-普通-技能。将两张【厕纸】（厕纸+）放入抽牌堆。自身获得2层虚弱。</summary>

public sealed class FusionDormantLinDaiLv : PlaceholderArtCard
{
    public FusionDormantLinDaiLv() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<ToiletPaper>(IsUpgraded),
        HoverTipFactory.FromPower<WeakPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var combat = play.Player.Creature.CombatState;
        if (combat is not null)
        {
            var cards = new List<CardModel>();
            for (int i = 0; i < 2; i++)
            {
                var tp = combat.CreateCard<ToiletPaper>(play.Player);
                if (IsUpgraded)
                    CardCmd.Upgrade(tp, CardPreviewStyle.None);
                cards.Add(tp);
            }
            await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Draw, play.Player, CardPilePosition.Random);
        }

        await Apply<WeakPower>(ctx, play, play.Player.Creature, 2m);
    }
}

/// <summary>奖励自己：0费-罕见-技能。只有在没有其余手牌时才能打出。抽【2】（3）张牌，获得【2】（3）能量，获得3层考子。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionTreatYourself")]
public sealed class TreatYourself : PlaceholderArtCard, IHypeCard
{
    public TreatYourself() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Exhaust,
        KaoziKeyword.Value
    };

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(2),
        new EnergyVar(2),
        new PowerVar<FusionKaoziPower>(3m)
    ];

    protected override bool IsPlayable =>
        Owner?.PlayerCombatState?.Hand.Cards is { Count: 1 } hand && ReferenceEquals(hand[0], this);

    protected override bool ShouldGlowGoldInternal => IsPlayable;

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, play.Player);
        await Energy(ctx, play, (int)DynamicVars.Energy.BaseValue);
        await HypeSystem.GainKaozi(ctx, play.Player, (int)DynamicVars["FusionKaoziPower"].BaseValue, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Cards.UpgradeValueBy(1m);
        DynamicVars.Energy.UpgradeValueBy(1m);
    }
}

/// <summary>头部大主播：1费-普通-技能。获得【5】（6）点格挡。获得【3】（4）层覆甲。</summary>

public sealed class FusionDormantTopStreamer : PlaceholderArtCard
{
    public FusionDormantTopStreamer() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<PlatingPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(5m, ValueProp.Move),
        new PowerVar<PlatingPower>(3m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await Apply<PlatingPower>(ctx, play, play.Player.Creature, DynamicVars["PlatingPower"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(1m);
        DynamicVars["PlatingPower"].UpgradeValueBy(1m);
    }
}

/// <summary>
/// 不要叶绿素了😭：0费-普通-技能。
/// 考子姿态：所有同接转化为格挡。
/// 反踩姿态：所有同接转化为活力。
/// 黑听姿态：获得【5】（7）点串子。
/// </summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionNoMoreChlorophyll")]
public sealed class NoMoreChlorophyll : PlaceholderArtCard, IHypeCard
{
    public NoMoreChlorophyll() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        ViewerCountKeyword.Value,
        ChuanziKeyword.Value
    };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromKeyword(KaoziStanceKeyword.Value),
        HoverTipFactory.FromKeyword(HaterStanceKeyword.Value),
        HoverTipFactory.FromKeyword(LurkingStanceKeyword.Value),
        HoverTipFactory.FromPower<VigorPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<FusionChuanziPower>(5m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var player = play.Player;
        bool inKaozi = HypeSystem.IsInKaoziStance(player);
        bool inHater = HypeSystem.IsInHaterStance(player);
        bool inLurking = HypeSystem.IsInLurkingStance(player);

        if (inKaozi || inHater)
        {
            int viewer = HypeSystem.ConsumeViewer(player);
            if (viewer > 0)
            {
                if (inKaozi)
                    await Block(ctx, play, viewer);
                if (inHater)
                    await Apply<VigorPower>(ctx, play, player.Creature, viewer);
            }
        }

        if (inLurking)
            await Apply<FusionChuanziPower>(ctx, play, player.Creature, DynamicVars["FusionChuanziPower"].BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars["FusionChuanziPower"].UpgradeValueBy(2m);
}

/// <summary>签到码663645：1费-普通-技能。将一张【外卖】（外卖+）置于抽牌堆顶。栽培1。消耗。</summary>

public sealed class FusionDormantCheckInCode : PlaceholderArtCard
{
    public FusionDormantCheckInCode() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Exhaust);

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Harvest,
        HoverTipFactory.FromCard<Takeout>(IsUpgraded),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var combat = play.Player.Creature.CombatState;
        if (combat is not null)
        {
            var takeout = combat.CreateCard<Takeout>(play.Player);
            if (IsUpgraded)
                CardCmd.Upgrade(takeout, CardPreviewStyle.None);
            await CardPileCmd.AddGeneratedCardToCombat(takeout, PileType.Draw, play.Player, CardPilePosition.Top);
        }

        await CultivateSystem.CultivateFromHand(ctx, play.Player, this);
    }
}

/// <summary>外卖：0费-衍生-技能。获得【同接】（同接*2）点格挡。消耗。</summary>
[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionTakeout")]
public sealed class Takeout : PlaceholderArtCard, IHypeCard
{
    public Takeout() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Exhaust,
        ViewerCountKeyword.Value
    };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int viewer = HypeSystem.GetAmount(play.Player);
        int multiplier = IsUpgraded ? 2 : 1;
        decimal block = viewer * (decimal)multiplier;
        if (block > 0m)
            await Block(ctx, play, block);
    }
}

/// <summary>她在和谁说话😰：1费-罕见-能力。每当回合结束前同接达到【8】（6），次回合开始时生长1并栽培1。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionWhoIsSheTalkingTo")]
public sealed class WhoIsSheTalkingTo : PlaceholderArtCard, IHypeCard
{
    public WhoIsSheTalkingTo() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { ViewerCountKeyword.Value };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Grow,
        CultivateTips.Cultivate,
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar("Threshold", 8m)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var creature = play.Player.Creature;
        var existing = creature.GetPower<FusionWhoIsSheTalkingToPower>();
        if (existing is null)
        {
            await Apply<FusionWhoIsSheTalkingToPower>(ctx, play, creature, 1m);
            existing = creature.GetPower<FusionWhoIsSheTalkingToPower>();
        }

        existing?.AddThreshold((int)DynamicVars["Threshold"].BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars["Threshold"].UpgradeValueBy(-2m);
}

/// <summary>麦克风暴：2费-稀有-攻击。对所有敌人造成【9】（12）点伤害2次。手牌中每有一张状态牌，额外攻击一次并获得2考子。</summary>

public sealed class FusionDormantMicStorm : PlaceholderArtCard
{
    public FusionDormantMicStorm() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { KaoziKeyword.Value };

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(9m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int statusCount = play.Player.PlayerCombatState?.Hand.Cards.Count(c => c.Type == CardType.Status) ?? 0;
        await HitAll(ctx, play, DynamicVars.Damage.BaseValue, 2 + statusCount);

        if (statusCount > 0)
            await HypeSystem.GainKaozi(ctx, play.Player, statusCount * 2, this);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

/// <summary>小手机真好玩：【1】（0）费-普通-技能。获得1层人工制品，反踩2。消耗。</summary>

public sealed class FusionDormantPhoneIsSoFun : PlaceholderArtCard
{
    public FusionDormantPhoneIsSoFun() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Exhaust,
        AntiStompKeyword.Value
    };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<ArtifactPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<ArtifactPower>(1m),
        new PowerVar<FusionAntiStompPower>(2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<ArtifactPower>(ctx, play, play.Player.Creature, DynamicVars["ArtifactPower"].BaseValue);
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["FusionAntiStompPower"].BaseValue, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

/// <summary>红色钢镚：4费-稀有-攻击。对所有敌人造成【23】（28）点伤害。你每有2点考子，耗能减少1。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionRedCoin")]
public sealed class RedCoin : PlaceholderArtCard
{
    public RedCoin() : base(4, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { KaoziKeyword.Value };

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(23m, ValueProp.Move)];

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        if (!ReferenceEquals(card, this) || Owner is null)
        {
            modifiedCost = originalCost;
            return false;
        }

        int reduction = HypeSystem.KaoziStacks(Owner) / 2;
        if (reduction <= 0)
        {
            modifiedCost = originalCost;
            return false;
        }

        modifiedCost = Math.Max(0m, originalCost - reduction);
        return true;
    }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await HitAll(ctx, play, DynamicVars.Damage.BaseValue);

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(5m);
}
