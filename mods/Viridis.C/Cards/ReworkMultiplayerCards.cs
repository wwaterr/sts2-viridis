using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

/// <summary>绿友会：1费-罕见-技能-多人。（保留。）下一回合开始时，所有其他玩家获得你收获的牌的复制品。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionGreenFriendsClub")]
public sealed class GreenFriendsClub : PlaceholderArtCard
{
    public GreenFriendsClub() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Cultivate,
        CultivateTips.Harvest,
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var creature = play.Player.Creature;
        int nextTurn = (play.Player.PlayerCombatState?.TurnNumber ?? 0) + 1;

        await Apply<FusionGreenFriendsPower>(ctx, play, creature, 1m);
        if (creature.GetPower<FusionGreenFriendsPower>() is { } power)
            power.TargetTurn = nextTurn;
    }

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}

/// <summary>已be：0费-稀有-技能-多人。获得等同于同接的反踩，向另一玩家手牌添加3张悲伤。这张卡变化为llbbhhb（+）置于你的抽牌堆顶。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBadEnd")]
public sealed class BadEnd : PlaceholderArtCard, IHypeCard
{
    public BadEnd() : base(0, CardType.Skill, CardRarity.Rare, TargetType.AnyAlly) { }

    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        ViewerCountKeyword.Value,
        AntiStompKeyword.Value
    };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<Sadness>(),
        HoverTipFactory.FromCard<Llbbhhb>(IsUpgraded),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int viewer = HypeSystem.GetAmount(play.Player);
        if (viewer > 0)
            await HypeSystem.GainAntiStomp(ctx, play.Player, viewer, this);

        var combat = play.Player.Creature.CombatState;
        if (combat is null)
            return;

        var ally = ResolveAlly(play, combat);
        if (ally is not null)
        {
            var sadnesses = new List<CardModel>();
            for (int i = 0; i < 3; i++)
                sadnesses.Add(combat.CreateCard<Sadness>(ally));

            var allyHand = ally.PlayerCombatState?.Hand;
            foreach (var card in sadnesses)
            {
                var dest = allyHand is not null && allyHand.Cards.Count < CardPile.MaxCardsInHand
                    ? PileType.Hand
                    : PileType.Discard;
                await CardPileCmd.AddGeneratedCardToCombat(card, dest, ally);
            }
        }

        // 本卡变化为 llbbhhb（+）置于抽牌堆顶
        var replacement = combat.CreateCard<Llbbhhb>(play.Player);
        if (IsUpgraded)
            CardCmd.Upgrade(replacement, CardPreviewStyle.None);

        await CardPileCmd.RemoveFromCombat(this);
        await CardPileCmd.AddGeneratedCardToCombat(replacement, PileType.Draw, play.Player, CardPilePosition.Top);
    }

    internal static Player? ResolveAlly(CardPlay play, MegaCrit.Sts2.Core.Combat.ICombatState combat)
        => play.Target?.Player
            ?? combat.Players.FirstOrDefault(p => p != play.Player && p.Creature.IsAlive);
}

/// <summary>llbbhhb：0费-稀有-技能-多人。获得等同于同接的考子，将另一玩家手牌中的状态牌变化为喜悦（+）。这张卡变化为已be（+）置于你的抽牌堆顶。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLlbbhhb")]
public sealed class Llbbhhb : PlaceholderArtCard, IHypeCard
{
    public Llbbhhb() : base(0, CardType.Skill, CardRarity.Rare, TargetType.AnyAlly) { }

    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        ViewerCountKeyword.Value,
        KaoziKeyword.Value
    };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<Joy>(IsUpgraded),
        HoverTipFactory.FromCard<BadEnd>(IsUpgraded),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int viewer = HypeSystem.GetAmount(play.Player);
        if (viewer > 0)
            await HypeSystem.GainKaozi(ctx, play.Player, viewer, this);

        var combat = play.Player.Creature.CombatState;
        if (combat is null)
            return;

        var ally = BadEnd.ResolveAlly(play, combat);
        if (ally?.PlayerCombatState?.Hand is { } allyHand)
        {
            var transformations = new List<CardTransformation>();
            foreach (var card in allyHand.Cards.ToList())
            {
                if (card.Type != CardType.Status || !card.IsTransformable)
                    continue;

                var joy = combat.CreateCard<Joy>(ally);
                if (IsUpgraded)
                    CardCmd.Upgrade(joy, CardPreviewStyle.None);
                transformations.Add(new CardTransformation(card, joy));
            }

            if (transformations.Count > 0)
                await CardCmd.Transform(transformations, null);
        }

        // 本卡变化为已be（+）置于抽牌堆顶
        var replacement = combat.CreateCard<BadEnd>(play.Player);
        if (IsUpgraded)
            CardCmd.Upgrade(replacement, CardPreviewStyle.None);

        await CardPileCmd.RemoveFromCombat(this);
        await CardPileCmd.AddGeneratedCardToCombat(replacement, PileType.Draw, play.Player, CardPilePosition.Top);
    }
}
