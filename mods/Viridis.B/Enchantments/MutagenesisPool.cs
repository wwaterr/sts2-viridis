using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Enchantments;
using Viridis.Cultivate;

namespace Viridis.Enchantments;

/// <summary>
/// 《诱变》的随机附魔池：原版 9 种附魔白名单（排除特兹卡塔拉的余烬 / 黏糊 / 腐化）。
/// 判定基于栽培产物的规范牌（预确定产物在亲本入盆时已确定）。
/// </summary>
public static class MutagenesisPool
{
    private sealed record Entry(Type Type, bool Rolls2To6, int FixedAmount, Func<CardModel, bool> Eligible);

    private static bool Has(CardModel card, string key) => card.DynamicVars.ContainsKey(key);

    private static bool DealsDamage(CardModel card)
        => card.Type == CardType.Attack && (Has(card, "Damage") || Has(card, "CalculatedDamage"));

    private static bool GivesBlock(CardModel card) => card.GainsBlock || Has(card, "Block");

    private static bool IsPlayableType(CardModel card)
        => card.Type is CardType.Attack or CardType.Skill or CardType.Power;

    private static bool TargetsEnemy(CardModel card)
        => card.TargetType is TargetType.AnyEnemy or TargetType.AllEnemies or TargetType.RandomEnemy;

    private static readonly Entry[] Whitelist =
    [
        // 影响伤害：只有造成伤害的牌
        new(typeof(Sharp), true, 0, DealsDamage),
        new(typeof(Vigorous), true, 0, DealsDamage),
        new(typeof(Momentum), true, 0, DealsDamage),
        new(typeof(Instinct), false, 1, DealsDamage),

        // 影响格挡：灵巧只给提供格挡的牌；伶俐独立获得格挡，任意牌可用
        new(typeof(Nimble), true, 0, GivesBlock),
        new(typeof(Adroit), true, 0, IsPlayableType),

        // 影响能量 / 耗能
        new(typeof(Sown), false, 1, IsPlayableType),
        new(typeof(SlumberingEssence), false, 1, c => IsPlayableType(c) && !c.EnergyCost.CostsX && c.EnergyCost.Canonical >= 1),

        // 墨影：给目标施加虚弱，因此仅限需要敌方目标的牌（目标安全）
        new(typeof(Inky), true, 0, c => IsPlayableType(c) && TargetsEnemy(c)),
    ];

    /// <summary>列出该规范牌当前可获得的全部白名单附魔类型。</summary>
    public static IReadOnlyList<Type> EligibleTypes(CardModel canonicalProduct)
        => Whitelist.Where(e => e.Eligible(canonicalProduct)).Select(e => e.Type).ToList();

    /// <summary>
    /// 为产物随机选择一个白名单附魔规格（数值参数在 2–6 内随机，播种固定 1）。
    /// 不满足任何条件（如状态牌）时返回 null。
    /// </summary>
    public static PendingEnchantmentSpec? Roll(CardModel canonicalProduct, Random? rng = null)
    {
        rng ??= Random.Shared;
        var eligible = Whitelist.Where(e => e.Eligible(canonicalProduct)).ToList();
        if (eligible.Count == 0)
            return null;

        var pick = eligible[rng.Next(eligible.Count)];
        decimal amount = pick.Rolls2To6 ? rng.Next(2, 7) : pick.FixedAmount;
        return PendingEnchantmentSpec.From(pick.Type, amount);
    }
}
