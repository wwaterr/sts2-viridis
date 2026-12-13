using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using Viridis.Cards;

namespace Viridis.Events;

/// <summary>触发的保底类型。</summary>
public enum SongPityKind
{
    None,
    SmallPity,
    GrandPity30,
    GrandPity50
}

/// <summary>单次抽卡结果。</summary>
public readonly record struct SongPullEntry(
    CardModel CanonicalCard,
    CardRarity Rarity,
    bool IsUpgraded,
    SongPityKind PityKind,
    int CycleIndex);

/// <summary>
/// 「乐曲盲盒」抽卡概率与保底状态机：
/// - 常规：普通 80% / 罕见 17% / 稀有 3%，30% 独立升级概率；
/// - 十连小保底：前 9 张均非罕见/稀有，第 10 张触发 85% 罕见 / 15% 稀有（30% 升级）；
/// - 大保底（50 张一循环）：第 30 张必出稀有（30% 升级），第 50 张必出已升级稀有，之后计数归零循环；
/// - 同稀有度内所有乐曲牌完全等概率平分。
/// </summary>
public sealed class SongGachaRoller
{
    public const int PackSize = 10;
    public const int GrandPityRareAt = 30;
    public const int GrandPityUpgradedRareAt = 50;

    public const double NormalCommonRate = 0.80;
    public const double NormalUncommonRate = 0.17;
    public const double SmallPityUncommonRate = 0.85;
    public const double UpgradeChance = 0.30;

    /// <summary>当前 50 抽循环内已展示张数（0..49）。</summary>
    public int ShownInCycle { get; private set; }

    /// <summary>本事件累计已展示张数。</summary>
    public int TotalShown { get; private set; }

    /// <summary>距离第 30 张大保底（或下一轮第 30 张）的剩余张数。</summary>
    public int RemainingToRarePity => ShownInCycle < GrandPityRareAt
        ? GrandPityRareAt - ShownInCycle
        : GrandPityUpgradedRareAt - ShownInCycle + GrandPityRareAt;

    /// <summary>距离第 50 张升级稀有大保底的剩余张数。</summary>
    public int RemainingToUpgradedRarePity => GrandPityUpgradedRareAt - ShownInCycle;

    public SongGachaRoller Clone() => new()
    {
        ShownInCycle = ShownInCycle,
        TotalShown = TotalShown
    };

    public List<SongPullEntry> RollPack(Rng rng, int packSize = PackSize)
    {
        var results = new List<SongPullEntry>(packSize);
        bool hasUncommonOrRareInPack = false;

        for (int i = 0; i < packSize; i++)
        {
            int cycleIndex = ShownInCycle + 1;
            TotalShown++;
            ShownInCycle = cycleIndex >= GrandPityUpgradedRareAt ? 0 : cycleIndex;

            CardRarity rarity;
            bool isUpgraded;
            SongPityKind pity;

            if (cycleIndex == GrandPityUpgradedRareAt)
            {
                rarity = CardRarity.Rare;
                isUpgraded = true;
                pity = SongPityKind.GrandPity50;
            }
            else if (cycleIndex == GrandPityRareAt)
            {
                rarity = CardRarity.Rare;
                isUpgraded = rng.NextDouble() < UpgradeChance;
                pity = SongPityKind.GrandPity30;
            }
            else if (i == packSize - 1 && !hasUncommonOrRareInPack)
            {
                rarity = rng.NextDouble() < SmallPityUncommonRate ? CardRarity.Uncommon : CardRarity.Rare;
                isUpgraded = rng.NextDouble() < UpgradeChance;
                pity = SongPityKind.SmallPity;
            }
            else
            {
                double roll = rng.NextDouble();
                rarity = roll < NormalCommonRate
                    ? CardRarity.Common
                    : roll < NormalCommonRate + NormalUncommonRate
                        ? CardRarity.Uncommon
                        : CardRarity.Rare;
                isUpgraded = rng.NextDouble() < UpgradeChance;
                pity = SongPityKind.None;
            }

            if (rarity is CardRarity.Uncommon or CardRarity.Rare)
                hasUncommonOrRareInPack = true;

            CardModel canonical = PickUniformCard(rng, rarity);
            results.Add(new SongPullEntry(canonical, rarity, isUpgraded, pity, cycleIndex));
        }

        return results;
    }

    private static CardModel PickUniformCard(Rng rng, CardRarity rarity)
    {
        var bucket = rarity switch
        {
            CardRarity.Common => SongGachaCatalog.CommonCards,
            CardRarity.Uncommon => SongGachaCatalog.UncommonCards,
            CardRarity.Rare => SongGachaCatalog.RareCards,
            _ => SongGachaCatalog.CommonCards
        };
        int idx = rng.NextInt(bucket.Count);
        return bucket[idx]();
    }
}
