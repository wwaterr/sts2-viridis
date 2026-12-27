using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace Viridis.Cultivate;

/// <summary>蕨类：只作为标签保留，待后续扩展使用。</summary>
[RegisterOwnedCardKeyword("FusionFern", IconPath = ViridisKeywordIcons.Fern, CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class FernKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionFern").GetModCardKeyword();
}
