using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace Viridis.Cultivate;

/// <summary>枯萎：把一张牌移出栽培区，不收获，也不返还原卡。</summary>
[RegisterOwnedCardKeyword("FusionWither", IconPath = ViridisKeywordIcons.Wither, CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class WitherKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionWither").GetModCardKeyword();
}

/// <summary>枯萎X以：栽培库有大于 X 牌时须选择 X 张枯萎，仅有 X 张时自动枯萎全部，不足 X 则均不生效。</summary>
[RegisterOwnedCardKeyword("FusionWitherXTo", IconPath = ViridisKeywordIcons.WitherXTo, CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class WitherXToKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionWitherXTo").GetModCardKeyword();
}

/// <summary>定向收获：通过栽培此牌只会收获特定的牌。</summary>
[RegisterOwnedCardKeyword("FusionTargetedHarvest", IconPath = ViridisKeywordIcons.TargetedHarvest, CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class TargetedHarvestKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionTargetedHarvest").GetModCardKeyword();
}
