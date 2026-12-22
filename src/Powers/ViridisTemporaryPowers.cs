using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using STS2RitsuLib.Scaffolding.Content;
using STS2RitsuLib.Scaffolding.Content.Patches;
using Viridis.Cards;

namespace Viridis.Powers;

/// <summary>Vine Entangle's temporary Strength loss.</summary>
public sealed class FusionViridisTempStrengthDownPower : TemporaryStrengthPower, IModPowerAssetOverrides
{
    public string CustomIconPath => InternallyAppliedPower.PackedIconPath;
    public string CustomBigIconPath => InternallyAppliedPower.ResolvedBigIconPath;
    public PowerAssetProfile AssetProfile => new(CustomIconPath, CustomBigIconPath);

    public override AbstractModel OriginModel => ModelDb.Card<VineEntangle>();

    protected override bool IsPositive => false;
}

/// <summary>Thorns' temporary Thorns, removed at the start of the owner's next turn.</summary>
public sealed class FusionViridisTempThornsPower : TemporaryThornsPower, IModPowerAssetOverrides
{
    public string CustomIconPath => InternallyAppliedPower.PackedIconPath;
    public string CustomBigIconPath => InternallyAppliedPower.ResolvedBigIconPath;
    public PowerAssetProfile AssetProfile => new(CustomIconPath, CustomBigIconPath);

    public override AbstractModel OriginModel => ModelDb.Card<Thorns>();
}
