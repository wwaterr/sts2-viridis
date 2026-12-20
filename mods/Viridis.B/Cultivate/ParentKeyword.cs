using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace Viridis.Cultivate;

/// <summary>模组关键词“亲本”：注册定义，并暴露原版 <see cref="CardKeyword"/> 供卡牌与附魔悬浮提示引用。</summary>
[RegisterOwnedCardKeyword("Parent", CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.None)]
public sealed class ParentKeyword
{
    public static readonly CardKeyword Value =
        ModContentRegistry.GetQualifiedKeywordId(ModEntry.ModId, "Parent").GetModCardKeyword();
}
