using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace Viridis.Hype;

/// <summary>考子：回合开始时获得等于考子的同接并失去 1 点；每失去 1 点获得 1 格挡；与反踩互相抵消，处在考子时反踩翻倍。</summary>
[RegisterOwnedCardKeyword("FusionKaozi", IconPath = "res://Viridis/images/powers/kaozi.ctex", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class KaoziKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionKaozi").GetModCardKeyword();
}

/// <summary>反踩：受到伤害时获得反踩层数一半的同接（向下取整）并失去 1 点；每失去 1 点获得 1 活力；与考子互相抵消，处在反踩时考子翻倍。</summary>
[RegisterOwnedCardKeyword("FusionAntiStomp", IconPath = "res://Viridis/images/powers/anti_stomp.ctex", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class AntiStompKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "FusionAntiStomp").GetModCardKeyword();
}
