using System.Linq;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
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
        new PowerVar<BlurPower>(1m),
        new PowerVar<FusionCedarPower>(7m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await Apply<BlurPower>(ctx, play, play.Player.Creature, DynamicVars["BlurPower"].BaseValue);
        await Apply<FusionCedarPower>(ctx, play, play.Player.Creature, DynamicVars["FusionCedarPower"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(5m);
        DynamicVars["FusionCedarPower"].UpgradeValueBy(3m);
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
        new DamageVar(30m, ValueProp.Move),
        new IntVar("Multiplier", 3m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var hand = play.Player.PlayerCombatState?.Hand.Cards;
        var onlyCard = hand is not null && hand.All(c => c == this);
        var damage = onlyCard
            ? DynamicVars.Damage.BaseValue * DynamicVars["Multiplier"].BaseValue
            : DynamicVars.Damage.BaseValue;
        if (ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, damage);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(10m);
        DynamicVars["Multiplier"].UpgradeValueBy(1m);
    }
}
