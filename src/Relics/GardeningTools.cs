using MegaCrit.Sts2.Core.Localization;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Pools;

namespace Viridis.Relics;

/// <summary>
/// 园丁手套：战斗的第一回合，额外抽 1 张牌，然后栽培 1 张手牌（每场战斗只触发一次）。
/// 欧洛巴斯之触可将其升级为园艺工具。
/// </summary>
[RegisterRelic(typeof(ViridisRelicPool))]
[RegisterTouchOfOrobasRefinement(typeof(FusionGardeningToolsUpgraded))]
public sealed class FusionGardeningTools : GardeningRelic
{
    protected override bool EveryTurn => false;

    public override LocString Title => new("relics", "VIRIDIS_RELIC_FUSION_GARDENING_TOOLS.title");

    private const string IconArt = "res://Viridis/images/relics/gardener_gloves";
    public override string PackedIconPath => IconArt + ".ctex";
    protected override string PackedIconOutlinePath => IconArt + "_outline.ctex";
    protected override string BigIconPath => IconArt + "_big.ctex";
}
