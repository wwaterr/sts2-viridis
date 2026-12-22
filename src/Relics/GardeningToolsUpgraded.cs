using MegaCrit.Sts2.Core.Localization;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Pools;

namespace Viridis.Relics;

/// <summary>
/// 园艺工具（欧洛巴斯之触升级）：每个回合开始时，额外抽 1 张牌，然后栽培 1 张手牌。
/// </summary>
[RegisterRelic(typeof(ViridisRelicPool))]
public sealed class FusionGardeningToolsUpgraded : GardeningRelic
{
    protected override bool EveryTurn => true;

    public override LocString Title => new("relics", "VIRIDIS_RELIC_FUSION_GARDENING_TOOLS_UPGRADED.title");

    private const string IconArt = "res://Viridis/images/relics/gardening_tools";
    public override string PackedIconPath => IconArt + ".ctex";
    protected override string PackedIconOutlinePath => IconArt + "_outline.ctex";
    protected override string BigIconPath => IconArt + "_big.ctex";
}
