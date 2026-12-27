using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Monsters;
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
        new KaoziGainVar(2m)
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

/// <summary>林黛绿：0费-罕见-技能。将两张【厕纸】（厕纸+）放入抽牌堆。自身和所有敌人获得2层虚弱。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLinDaiLv")]
public sealed class LinDaiLv : PlaceholderArtCard
{
    public LinDaiLv() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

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
        await ApplyAll<WeakPower>(ctx, play, 2m);
    }
}

/// <summary>奖励自己：0费-罕见-技能。将数张【歌回124】加入手牌直到手牌数达到3张。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionTreatYourself")]
public sealed class TreatYourself : PlaceholderArtCard
{
    public TreatYourself() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<HeavenlyMelody>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var combat = play.Player.Creature.CombatState;
        if (combat is null)
            return;

        int handCount = play.Player.PlayerCombatState?.Hand.Cards.Count ?? 0;
        if (handCount >= 3)
            return;

        var cards = new List<CardModel>();
        for (int i = handCount; i < 3; i++)
            cards.Add(combat.CreateCard<HeavenlyMelody>(play.Player));

        await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Hand, play.Player);
    }

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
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

/// <summary>用同接兑换格挡或活力。先选择再扣除，仅结算一项。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionNoMoreChlorophyll")]
public sealed class NoMoreChlorophyll : PlaceholderArtCard, IHypeCard
{
    public NoMoreChlorophyll() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [ViewerCountKeyword.Value];
    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [HoverTipFactory.FromPower<VigorPower>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var player = play.Player;
        if (player.Creature.CombatState is not { } combat ||
            SoloRules.Exchange(HypeSystem.GetAmount(player), IsUpgraded) == 0)
            return;

        CardModel[] options = [combat.CreateCard<ViewerBlockOption>(player), combat.CreateCard<ViewerVigorOption>(player)];
        if (IsUpgraded)
            foreach (var option in options)
                CardCmd.Upgrade(option, CardPreviewStyle.None);
        var selected = await CardSelectCmd.FromChooseACardScreen(ctx, options, player, canSkip: false);
        if (selected is not (ViewerBlockOption or ViewerVigorOption))
            return;

        int amount = SoloRules.Exchange(HypeSystem.ConsumeViewer(player), IsUpgraded);
        if (selected is ViewerBlockOption)
            await Block(ctx, play, amount);
        else
            await Apply<VigorPower>(ctx, play, player.Creature, amount);
    }

    protected override void OnUpgrade() { }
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
        new AntiStompGainVar(2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<ArtifactPower>(ctx, play, play.Player.Creature, DynamicVars["ArtifactPower"].BaseValue);
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["FusionAntiStompPower"].BaseValue, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

/// <summary>红色钢镚：3费-稀有-攻击。对所有敌人造成五倍同接层数的伤害，获得等量金币。打出后从牌组移除并消耗，升级后改为降级。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionRedCoin")]
public sealed class RedCoin : PlaceholderArtCard, IHypeCard
{
    public RedCoin() : base(3, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Exhaust,
        ViewerCountKeyword.Value
    };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var state = play.Player.Creature.CombatState;
        if (state is null)
            return;

        int viewers = HypeSystem.GetAmount(play.Player);
        if (viewers > 0)
        {
            // The final kill can end history recording before the hit is logged.
            var attack = await DamageCmd.Attack(viewers * 5m).WithHitCount(1)
                .FromCard(this, play).TargetingAllOpponents(state).Execute(ctx);
            // Match NDamageNumVfx.Create: include overkill except on Osty and Wuppy.
            decimal displayedDamage = attack.Results.SelectMany(hit => hit).Sum(result =>
                (decimal)result.UnblockedDamage +
                (result.Receiver.Monster is Osty or Wuppy ? 0 : result.OverkillDamage));
            decimal gold = FusionCoinStreamPower.GoldWithinRange(play.Player, displayedDamage);
            if (gold > 0m)
                await PlayerCmd.GainGold(gold, play.Player);
        }

        if (DeckVersion is not { } deckCopy || deckCopy.Pile?.Type != PileType.Deck)
            return;

        if (IsUpgraded)
            CardCmd.Downgrade(deckCopy);
        else
            await CardPileCmd.RemoveFromDeck(deckCopy, showPreview: false);
    }
}
