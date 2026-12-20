using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Cultivate;

namespace Viridis.Enchantments;

/// <summary>「嫁接嵌合体」「回交种」共用逻辑：记录被引用的牌，并在宿主牌打出时连带免费打出该牌。</summary>
internal static class LinkedCardEnchantmentHelper
{
    public static CardModel? Canonical(ModelId? id)
        => id is null ? null : ModelDb.GetByIdOrNull<CardModel>(id);

    public static string DisplayName(ModelId id, bool upgraded)
    {
        var canonical = Canonical(id);
        if (canonical is null)
            return id.Entry;

        return canonical.Title + (upgraded ? "+" : "");
    }

    public static string SafeDefaultCard(string key, string fallback)
    {
        try
        {
            return new LocString("enchantments", key).GetFormattedText();
        }
        catch
        {
            return fallback;
        }
    }

    public static string DisplayNames(IReadOnlyList<(ModelId CardId, bool Upgraded)> cards)
    {
        if (cards.Count == 0)
            return "";

        string sep = SafeDefaultCard("VIRIDIS_ENCHANTMENT_GRAFT_CHIMERA.separator", "、");
        return string.Join(sep, cards.Select(c => DisplayName(c.CardId, c.Upgraded)));
    }

    public static IEnumerable<IHoverTip> LinkedTips(IReadOnlyList<(ModelId CardId, bool Upgraded)> cards)
    {
        foreach (var (id, upgraded) in cards.Distinct())
        {
            var canonical = Canonical(id);
            if (canonical is null)
                continue;

            yield return HoverTipFactory.FromCard(canonical, upgraded);
        }
    }

    public static IEnumerable<IHoverTip> LinkedTips(ModelId? id, bool upgraded)
    {
        var canonical = Canonical(id);
        if (canonical is null)
            yield break;

        yield return HoverTipFactory.FromCard(canonical, upgraded);
    }

    /// <summary>创建引用牌的战斗内副本并自动免费打出（单体牌沿用主牌目标，若目标已死则随机转火存活敌人）。</summary>
    public static async Task PlayLinked(
        PlayerChoiceContext ctx,
        CardModel host,
        CardPlay? hostPlay,
        ModelId? linkedId,
        bool linkedUpgraded)
    {
        var canonical = Canonical(linkedId);
        var combat = host.Owner.Creature?.CombatState;
        if (canonical is null || combat is null)
            return;

        try
        {
            var linked = combat.CreateCard(canonical, host.Owner);
            if (linkedUpgraded && linked.IsUpgradable)
                CardCmd.Upgrade(linked, CardPreviewStyle.None);

            if (linked.Keywords.Contains(CardKeyword.Unplayable))
                return;

            if (!linked.CanPlay(out var reason, out _)
                && reason is not (UnplayableReason.EnergyCostTooHigh or UnplayableReason.StarCostTooHigh))
                return;

            MegaCrit.Sts2.Core.Entities.Creatures.Creature? target = null;
            if (canonical.TargetType == TargetType.AnyEnemy)
            {
                if (hostPlay?.Target is { IsAlive: true } alive && combat.HittableEnemies.Contains(alive))
                {
                    target = alive;
                }
                else
                {
                    target = host.Owner.RunState.Rng.CombatTargets.NextItem(combat.HittableEnemies);
                    if (target is null)
                        return;
                }
            }
            else if (canonical.TargetType is TargetType.RandomEnemy or TargetType.AllEnemies
                && combat.HittableEnemies.Count == 0)
            {
                return;
            }

            await CardCmd.AutoPlay(ctx, linked, target);
        }
        catch (Exception e)
        {
            Log.Error($"[Enchantment] linked auto-play failed ({host.Id} -> {linkedId}): {e}");
        }
    }
}

/// <summary>嫁接嵌合体：这张牌打出时会连同嫁接对象（1张或2张）一同打出。</summary>
[RegisterEnchantment]
public sealed class GraftChimera : ModEnchantmentTemplate, ILinkedCardEnchantment
{
    private List<(ModelId CardId, bool Upgraded)> _linkedCards = new();

    public IReadOnlyList<(ModelId CardId, bool Upgraded)> LinkedCards => _linkedCards;

    public ModelId? LinkedCardId => _linkedCards.Count > 0 ? _linkedCards[0].CardId : null;

    public bool LinkedCardUpgraded => _linkedCards.Count > 0 && _linkedCards[0].Upgraded;

    public override EnchantmentAssetProfile AssetProfile =>
        new EnchantmentAssetProfile("res://images/enchantments/clone.png");

    public override bool HasExtraCardText => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new StringVar("Card", LinkedCardEnchantmentHelper.SafeDefaultCard("VIRIDIS_ENCHANTMENT_GRAFT_CHIMERA.defaultCard", "嫁接对象"))];

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _linkedCards = new List<(ModelId CardId, bool Upgraded)>(_linkedCards);
    }

    public void SetLinkedCards(IReadOnlyList<(ModelId CardId, bool Upgraded)> cards)
    {
        _linkedCards = new List<(ModelId CardId, bool Upgraded)>(cards);
        if (DynamicVars.ContainsKey("Card"))
            ((StringVar)DynamicVars["Card"]).StringValue = LinkedCardEnchantmentHelper.DisplayNames(_linkedCards);
    }

    protected override IEnumerable<IHoverTip> ExtraHoverTips
        => LinkedCardEnchantmentHelper.LinkedTips(_linkedCards);

    public override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay? cardPlay)
    {
        if (cardPlay is null || cardPlay.Card != Card || !HasCard)
            return;

        foreach (var (cardId, upgraded) in _linkedCards.ToList())
            await LinkedCardEnchantmentHelper.PlayLinked(choiceContext, Card, cardPlay, cardId, upgraded);
    }
}

/// <summary>回交种：这张牌打出时会连同其亲本一同打出。</summary>
[RegisterEnchantment]
public sealed class BackcrossHybrid : ModEnchantmentTemplate, ILinkedCardEnchantment
{
    private List<(ModelId CardId, bool Upgraded)> _linkedCards = new();

    public IReadOnlyList<(ModelId CardId, bool Upgraded)> LinkedCards => _linkedCards;

    public ModelId? LinkedCardId => _linkedCards.Count > 0 ? _linkedCards[0].CardId : null;

    public bool LinkedCardUpgraded => _linkedCards.Count > 0 && _linkedCards[0].Upgraded;

    public override EnchantmentAssetProfile AssetProfile =>
        new EnchantmentAssetProfile("res://images/enchantments/perfect_fit.png");

    public override bool HasExtraCardText => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new StringVar("Card", LinkedCardEnchantmentHelper.SafeDefaultCard("VIRIDIS_ENCHANTMENT_BACKCROSS_HYBRID.defaultCard", "其亲本"))];

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _linkedCards = new List<(ModelId CardId, bool Upgraded)>(_linkedCards);
    }

    public void SetLinkedCards(IReadOnlyList<(ModelId CardId, bool Upgraded)> cards)
    {
        _linkedCards = new List<(ModelId CardId, bool Upgraded)>(cards);
        if (DynamicVars.ContainsKey("Card"))
            ((StringVar)DynamicVars["Card"]).StringValue = LinkedCardEnchantmentHelper.DisplayNames(_linkedCards);
    }

    protected override IEnumerable<IHoverTip> ExtraHoverTips
        => LinkedCardEnchantmentHelper.LinkedTips(_linkedCards);

    public override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay? cardPlay)
    {
        if (cardPlay is null || cardPlay.Card != Card || !HasCard)
            return;

        foreach (var (cardId, upgraded) in _linkedCards.ToList())
            await LinkedCardEnchantmentHelper.PlayLinked(choiceContext, Card, cardPlay, cardId, upgraded);
    }
}
