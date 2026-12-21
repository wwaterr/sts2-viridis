using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace Viridis.Hype;

/// <summary>考子：回合开始时获得 X 同接并失去 1 层考子，上限 7。</summary>
[RegisterOwnedCardKeyword("FusionKaozi", IconPath = "res://Viridis/B/images/powers/kaozi.ctex", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class KaoziKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionKaozi").GetModCardKeyword();
}

/// <summary>反踩：每受到一次伤害获得 1 同接，回合开始时失去 1 层反踩，上限 7。</summary>
[RegisterOwnedCardKeyword("FusionAntiStomp", IconPath = "res://Viridis/B/images/powers/anti_stomp.ctex", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class AntiStompKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionAntiStomp").GetModCardKeyword();
}

/// <summary>考子姿态：考子 > 3 时进入，回合结束时栽培 1 张手牌。</summary>
[RegisterOwnedCardKeyword("FusionKaoziStance", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class KaoziStanceKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionKaoziStance").GetModCardKeyword();
}

/// <summary>黑子姿态：反踩 > 3 时进入，回合开始时枯萎 1 以获得 X 临时力量。</summary>
[RegisterOwnedCardKeyword("FusionHaterStance", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class HaterStanceKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionHaterStance").GetModCardKeyword();
}

/// <summary>黑听姿态：考子或反踩均小于等于 3，常态无特殊效果。</summary>
[RegisterOwnedCardKeyword("FusionLurkingStance", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class LurkingStanceKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionLurkingStance").GetModCardKeyword();
}

/// <summary>串子：回合开始时随机获得活力或拉伸。</summary>
[RegisterOwnedCardKeyword("FusionChuanzi", IconPath = "res://Viridis/B/images/powers/chuanzi.ctex", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class ChuanziKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionChuanzi").GetModCardKeyword();
}
