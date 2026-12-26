using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Pools;

namespace Viridis.Cards;

/// <summary>小众品味：升级后额外消耗罕见手牌，并保留煎蛋与黄鼠狼的升级。</summary>

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionNicheTaste")]
public sealed class NicheTaste : PlaceholderArtCard
{
    public NicheTaste() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<FriedEgg>(),
        HoverTipFactory.FromCard<Weasel>(),
    ];

    internal static bool ShouldExhaust(CardRarity rarity, bool upgraded)
        => rarity is not (CardRarity.Rare or CardRarity.Ancient)
            && (upgraded || rarity != CardRarity.Uncommon);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var hand = play.Player.PlayerCombatState?.Hand;
        if (hand is not null)
        {
            var targets = hand.Cards
                .Where(c => c != this && ShouldExhaust(c.Rarity, IsUpgraded))
                .ToList();

            foreach (var card in targets)
                await CardCmd.Exhaust(ctx, card);
        }

        var combat = play.Player.Creature.CombatState;
        if (combat is null)
            return;

        var cards = new List<CardModel>();

        var egg = combat.CreateCard<FriedEgg>(play.Player);
        if (IsUpgraded)
            CardCmd.Upgrade(egg, CardPreviewStyle.None);
        cards.Add(egg);

        var weasel = combat.CreateCard<Weasel>(play.Player);
        if (IsUpgraded)
            CardCmd.Upgrade(weasel, CardPreviewStyle.None);
        cards.Add(weasel);

        await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Hand, play.Player);
    }
}

/// <summary>黄鼠狼！：本回合获得敏捷，保留并消耗。</summary>
[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionWeasel")]
public sealed class Weasel : PlaceholderArtCard
{
    public Weasel() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        new[] { CardKeyword.Retain, CardKeyword.Exhaust };

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionTempDexterityPower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<FusionTempDexterityPower>(5m)];

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => Apply<FusionTempDexterityPower>(ctx, play, play.Player.Creature, DynamicVars["FusionTempDexterityPower"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["FusionTempDexterityPower"].UpgradeValueBy(2m);
}
