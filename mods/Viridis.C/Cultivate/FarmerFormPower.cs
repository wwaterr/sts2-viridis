using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Cultivate;

/// <summary>老农形态：每层让每回合的栽培进度 +1，收获时的产物数量 +1。</summary>
public sealed class FusionFarmerFormPower : ModPowerTemplate
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [CultivateTips.Cultivate, CultivateTips.Harvest];

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_FARMER_FORM_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_FARMER_FORM_POWER.description");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/B/images/powers/farmer_form.ctex", "res://Viridis/B/images/powers/farmer_form.ctex");
}
