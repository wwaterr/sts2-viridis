using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;
using Viridis.Cultivate;
using Viridis.Hype;

namespace Viridis.Cards;

/// <summary>Explain referenced mechanics without tagging a card as an actual source.</summary>
internal static class FusionCardTips
{
    internal static IEnumerable<IHoverTip> For(CultivateCard card)
    {
        if (card is AerialRoot or ApicalDominance or ExtremeGrowth or
            LandedRoot or Mycorrhiza or Overwater or Pollen or
            StreetTreeStream or TerminalBud or WaterDrawing or WowXiaolv or
            FruitSmash or MeltToWater or WitherBloom)
            yield return CultivateTips.Cultivate;
        if (card is ForestLord or LeafStorm)
            yield return CultivateTips.Harvest;
        if (card is Overwater or ExtremeGrowth)
            yield return HoverTipFactory.FromKeyword(PermanentCultivateKeyword.Value);
        if (card is Overwater or WitherBloom)
            yield return CultivateTips.Wither;
        if (card is FruitSmash)
            yield return CultivateTips.WitherXTo;
        if (card is CoinStream or FullGreen or KitaBlessing or VtuberAppreciationStream)
            yield return HoverTipFactory.FromKeyword(ViewerCountKeyword.Value);
        if (card is FruitSmash or FullGreen or Mabaoer)
            yield return HoverTipFactory.FromKeyword(KaoziKeyword.Value);
        if (card is StreamEmperor or ResinShell || (card is Mabaoer && card.IsUpgraded))
            yield return HoverTipFactory.FromKeyword(AntiStompKeyword.Value);
        if (card is TrueGymnosperm)
            yield return HoverTipFactory.FromKeyword(GymnospermKeyword.Value);
        if (card is CushionWillow or TowerRhubarb or VtuberAppreciationStream or MicaPhilodendron)
            yield return HoverTipFactory.Static(StaticHoverTip.Block);
        if (card is KaoziSlayer)
            yield return HoverTipFactory.Static(StaticHoverTip.Stun);
        if (card is ForestLord or WitherBloom)
        {
            yield return HoverTipFactory.FromPower<StrengthPower>();
            yield return HoverTipFactory.FromPower<DexterityPower>();
        }
        if (card is MoeRadioStream)
        {
            yield return HoverTipFactory.FromPower<FrailPower>();
            yield return HoverTipFactory.FromPower<WeakPower>();
        }
        if (card is Mulberry or MoeRadioStream)
            yield return HoverTipFactory.FromPower<VulnerablePower>();
        if (card is Mabaoer or MountainHedge)
            yield return HoverTipFactory.FromPower<PoisonPower>();
        if (card is Mabaoer)
            yield return HoverTipFactory.FromPower<RegenPower>();
        if (card is MountainHedge)
            yield return HoverTipFactory.FromPower<IntangiblePower>();
        if (card is Cedar)
            yield return HoverTipFactory.FromPower<BlurPower>();
        if (card is YellowRose)
            yield return HoverTipFactory.FromPower<ThornsPower>();
    }
}
