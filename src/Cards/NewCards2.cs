using System.Linq;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionClimbHill")]
public sealed class ClimbHill : PlaceholderArtCard, IHypeCard
{
    public ClimbHill() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<FusionFlightPower>(1m),
    ];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        [
            HoverTipFactory.FromPower<FusionFlightPower>(),
            HoverTipFactory.FromPower<FusionKaoziPower>(),
            HoverTipFactory.FromPower<FusionAntiStompPower>(),
        ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var player = play.Player;
        await Apply<FusionFlightPower>(ctx, play, player.Creature, DynamicVars["FusionFlightPower"].BaseValue);

        int kaozi = HypeSystem.KaoziStacks(player);
        if (kaozi > 0)
            await HypeSystem.GainKaozi(ctx, player, kaozi, this);

        // Upgrading the card must keep the Hater half of the effect.
        {
            int anti = HypeSystem.AntiStompStacks(player);
            if (anti > 0)
                await HypeSystem.GainAntiStomp(ctx, player, anti, this);
        }
    }

    protected override void OnUpgrade() => DynamicVars["FusionFlightPower"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionStreamEmperor")]
public sealed class StreamEmperor : PlaceholderArtCard
{
    public StreamEmperor() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new AntiStompGainVar(3m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionEmperorPower>(ctx, play, play.Player.Creature, 1m);

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Innate);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionFruitSmash")]
public sealed class FruitSmash : PlaceholderArtCard, IHypeCard
{
    public FruitSmash() : base(0, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new KaoziGainIntVar(5m),
        new IntVar("Multiplier", 2m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var player = play.Player;
        await HypeSystem.GainKaozi(ctx, player, (int)DynamicVars["KaoziGain"].BaseValue, this);

        if (!await CultivateSystem.WitherExact(ctx, player, 1, "VIRIDIS_CARD_FUSION_SELECT_CULTIVATE_PROMPT"))
            return;

        var kaozi = HypeSystem.KaoziStacks(player);
        if (kaozi <= 0)
            return;
        if (ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, kaozi * DynamicVars["Multiplier"].BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars["Multiplier"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionOverwater")]
public sealed class Overwater : PlaceholderArtCard
{
    public Overwater() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new EnergyVar(1),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Apply<FusionOverwaterPower>(ctx, play, play.Player.Creature, DynamicVars.Energy.BaseValue);

    protected override void OnUpgrade() => DynamicVars.Energy.UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionWowXiaolv")]
public sealed class WowXiaolv : PlaceholderArtCard, IHypeCard
{
    public WowXiaolv() : base(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(6m),
        new ExtraDamageVar(3m),
        new CalculatedDamageVar(ValueProp.Move)
            .WithMultiplier((card, _) => ((WowXiaolv)card).CountRelevant(card.Owner)),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await HitCalculatedEnemy(ctx, play);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(2m);
        DynamicVars.ExtraDamage.UpgradeValueBy(1m);
    }

    private int CountRelevant(Player player)
    {
        var state = player.PlayerCombatState;
        if (state is null)
            return 0;
        var count = state.Hand.Cards
            .Concat(state.DrawPile.Cards)
            .Concat(state.DiscardPile.Cards)
            .Count(c => c != this && IsRelevant(c));

        var pending = player.Creature.GetPower<FusionCultivateFieldPower>()?.Pending;
        if (pending is not null)
            count += pending.Count(p =>
                (p.IsReady && p.ReadyCard is not null ? p.ReadyCard : ModelDb.GetByIdOrNull<CardModel>(p.SourceId)) is { } card
                && IsRelevant(card));
        return count;
    }

    private static bool IsRelevant(CardModel card)
    {
        if (card.Rarity == CardRarity.Ancient)
            return true;
        var text = card.Description.GetRawText();
        return text.Contains("栽培", StringComparison.Ordinal)
            || text.Contains("Cultivate", StringComparison.OrdinalIgnoreCase);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionTrueGymnosperm")]
public sealed class TrueGymnosperm : PlaceholderArtCard
{
    public TrueGymnosperm() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Exhaust);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var candidates = ModelDb.CardPool<ViridisCardPool>().AllCards
            .Where(Viridis.Patches.ViridisCardPoolConfig.IsInActivePool)
            .Where(c => c.Keywords.Contains(GymnospermKeyword.Value))
            .Where(c => c.Rarity != CardRarity.Token)
            .ToList();
        if (candidates.Count == 0)
            return;
        var source = candidates[play.Player.RunState.Rng.CombatCardSelection.NextInt(candidates.Count)];
        var card = play.Player.Creature.CombatState!.CreateCard(source, play.Player);
        if (IsUpgraded)
            CardCmd.Upgrade(card, CardPreviewStyle.None);
        await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, play.Player);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionFullGreen")]
public sealed class FullGreen : PlaceholderArtCard, IHypeCard
{
    public FullGreen() : base(3, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Exhaust);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var state = play.Player.PlayerCombatState;
        if (state is null)
            return;
        var cards = state.Hand.Cards
            .Concat(state.DrawPile.Cards)
            .Concat(state.DiscardPile.Cards)
            .Where(c => c != this && c is not FullGreen && !c.Keywords.Contains(CardKeyword.Unplayable) && HasHypeWord(c))
            .ToList();

        foreach (var card in cards)
        {
            if (card.Pile?.Type != PileType.Hand)
                await CardPileCmd.Add(card, PileType.Hand);
            if (card.Pile?.Type == PileType.Hand)
                card.EnergyCost.SetThisTurnOrUntilPlayed(0, reduceOnly: true);
        }
    }

    protected override void OnUpgrade() => RemoveKeyword(CardKeyword.Exhaust);

    private static bool HasHypeWord(CardModel card)
    {
        var text = card.Description.GetRawText();
        return text.Contains("同接", StringComparison.Ordinal)
            || text.Contains("考子", StringComparison.Ordinal)
            || text.Contains("Viewer", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Kaozi", StringComparison.OrdinalIgnoreCase);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionDay0")]
public sealed class Day0 : PlaceholderArtCard
{
    public Day0() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Exhaust);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new EnergyVar(2),
        new CardsVar(2),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var player = play.Player;
        await PlayerCmd.GainEnergy(DynamicVars.Energy.BaseValue, player);
        await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, player);
        await Apply<FusionDay0Power>(ctx, play, player.Creature, 1m);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Energy.UpgradeValueBy(1m);
        DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
