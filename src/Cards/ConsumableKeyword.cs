using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace Viridis.Cards;

/// <summary>消耗性X：每次打出 X 减一，减至 0 时消耗。</summary>
[RegisterOwnedCardKeyword("FusionConsumable", IconPath = ViridisKeywordIcons.Consumable, CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class ConsumableKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionConsumable").GetModCardKeyword();
}
