using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Powers;

public sealed class FusionDawnRedwoodPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_DAWN_REDWOOD_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_DAWN_REDWOOD_POWER.description");
    public override PowerAssetProfile AssetProfile =>
        new(ModelDb.Power<SuckPower>().PackedIconPath, ModelDb.Power<SuckPower>().ResolvedBigIconPath);

    public override async Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        if (dealer != Owner || !target.IsEnemy || result.UnblockedDamage <= 0)
            return;
        Flash();
        await PowerCmd.Apply<StrengthPower>(ctx, Owner, Amount, Owner, cardSource);
    }
}
