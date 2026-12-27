using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionDawnRedwood")]
public sealed class DawnRedwood : AncientPlaceholderArtCard
{
    public DawnRedwood() : base(3, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(GymnospermKeyword.Value);

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        [HoverTipFactory.FromPower<StrengthPower>()];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new PowerVar<FusionDawnRedwoodPower>(3m), new EnergyVar(1)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Player.PlayerCombatState?.Hand is { } hand)
        {
            foreach (var card in hand.Cards.ToList())
            {
                if (card.Type != CardType.Attack || card.EnergyCost.CostsX || card.EnergyCost.Canonical < 0)
                    continue;
                card.EnergyCost.AddUntilPlayed(-DynamicVars.Energy.IntValue);
                card.InvokeEnergyCostChanged();
            }
        }
        await Apply<FusionDawnRedwoodPower>(ctx, play, play.Player.Creature,
            DynamicVars["FusionDawnRedwoodPower"].BaseValue);
    }

    protected override void OnUpgrade() => DynamicVars.Energy.UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBluePoppy")]
public sealed class BluePoppy : AncientPlaceholderArtCard
{
    public BluePoppy() : base(1, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block), EnergyHoverTip];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new PowerVar<FusionBluePoppyPower>(1m)];

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) =>
        Apply<FusionBluePoppyPower>(ctx, play, play.Player.Creature,
            DynamicVars["FusionBluePoppyPower"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["FusionBluePoppyPower"].UpgradeValueBy(1m);
}
