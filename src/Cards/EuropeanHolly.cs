using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Pools;

namespace Viridis.Cards;

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionEuropeanHolly")]
public sealed class EuropeanHolly : AncientPlaceholderArtCard
{
    public EuropeanHolly() : base(1, CardType.Skill, CardRarity.Ancient, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(12m, ValueProp.Move), new CardsVar(3)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);

        // Match Jackpot's eligible pool, combat RNG and upgrade timing.
        var pool = Owner.Character.CardPool
            .GetUnlockedCards(Owner.UnlockState, Owner.RunState.CardMultiplayerConstraint)
            .Where(c => c.EnergyCost is { Canonical: 0, CostsX: false });
        var gifts = CardFactory.GetForCombat(Owner, pool, DynamicVars.Cards.IntValue,
            Owner.RunState.Rng.CombatCardGeneration);
        foreach (var gift in gifts)
        {
            if (IsUpgraded)
                CardCmd.Upgrade(gift);
            await CardPileCmd.AddGeneratedCardToCombat(gift, PileType.Hand, Owner);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4m);
}
