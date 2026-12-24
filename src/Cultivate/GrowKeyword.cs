using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace Viridis.Cultivate;

/// <summary>模组关键词“生长”：注册定义，并暴露原版 <see cref="CardKeyword"/> 铸造值供卡牌引用。</summary>
[RegisterOwnedCardKeyword("FusionGrow", IconPath = ViridisKeywordIcons.Grow, CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class GrowKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionGrow").GetModCardKeyword();
}
