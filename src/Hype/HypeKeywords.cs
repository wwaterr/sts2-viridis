using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace Viridis.Hype;

/// <summary>考子：回合开始时获得 X 同接并失去 1 层考子。</summary>
[RegisterOwnedCardKeyword("FusionKaozi", IconPath = "res://Viridis/images/powers/kaozi.ctex", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class KaoziKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionKaozi").GetModCardKeyword();
}

/// <summary>反踩：每受到一次敌方攻击（含完全格挡）获得 1 同接，回合开始时失去 1 层反踩。</summary>
[RegisterOwnedCardKeyword("FusionAntiStomp", IconPath = "res://Viridis/images/powers/anti_stomp.ctex", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class AntiStompKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionAntiStomp").GetModCardKeyword();
}
