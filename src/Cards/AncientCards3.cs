using System.Linq;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionCedar")]
public sealed class Cedar : AncientPlaceholderArtCard
{
    public Cedar() : base(3, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(GymnospermKeyword.Value);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(20m, ValueProp.Move),
        new PowerVar<FusionCedarPower>(5m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await Apply<FusionCedarPower>(ctx, play, play.Player.Creature, DynamicVars["FusionCedarPower"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(5m);
        DynamicVars["FusionCedarPower"].UpgradeValueBy(2m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionGinkgo")]
public sealed class Ginkgo : AncientPlaceholderArtCard
{
    public Ginkgo() : base(2, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(CardKeyword.Retain).Append(GymnospermKeyword.Value);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(25m, ValueProp.Move),
        new IntVar("Multiplier", 3m),
    ];

    protected override bool ShouldGlowGoldInternal => IsOnlyPlayableCard(Owner);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var onlyCard = IsOnlyPlayableCard(play.Player);
        var damage = onlyCard
            ? DynamicVars.Damage.BaseValue * DynamicVars["Multiplier"].BaseValue
            : DynamicVars.Damage.BaseValue;
        if (ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, damage);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(8m);
    }

    private bool IsOnlyPlayableCard(Player? player)
    {
        if (player is null)
            return false;

        var hand = player.PlayerCombatState?.Hand.Cards;
        if (hand is not null && hand.Any(c => c != this && !c.Keywords.Contains(CardKeyword.Unplayable)))
            return false;

        var pending = player.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending;
        if (pending is not null)
        {
            foreach (var p in pending)
            {
                var card = p.IsReady && p.ReadyCard is not null
                    ? p.ReadyCard
                    : ModelDb.GetByIdOrNull<CardModel>(p.SourceId);
                if (card is not null && card != this && !card.Keywords.Contains(CardKeyword.Unplayable))
                    return false;
            }
        }

        return true;
    }
}
