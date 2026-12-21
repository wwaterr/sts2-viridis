using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.ValueProps;
using Viridis.Cards;
using Viridis.Characters;
using Viridis.Config;
using Viridis.Patches;
using Viridis.Pools;
using Viridis.Relics;
using Viridis.Hype;

namespace Viridis.Cultivate;

/// <summary>栽培机制核心逻辑（原型版）。</summary>
public static class CultivateSystem
{
    private static string PlantingTitle(CardModel target) =>
        target.Title; // CardModel.Title already includes the upgrade suffix.

    public static int XOf(CardModel card) =>
        card.EnergyCost.CostsX ? 1 : Math.Clamp(card.EnergyCost.Canonical, 1, 3);

    public static CardRarity? TargetRarity(CardRarity r) => r switch
    {
        CardRarity.Basic or CardRarity.Common or CardRarity.Event or CardRarity.Token => CardRarity.Uncommon,
        CardRarity.Uncommon => CardRarity.Rare,
        CardRarity.Rare => CardRarity.Ancient,
        CardRarity.Ancient => CardRarity.Ancient,
        CardRarity.Status or CardRarity.Quest => CardRarity.Common,
        CardRarity.Curse => CardRarity.Status,
        _ => null
    };

    /// <summary>弹出手牌选择并栽培选中的那张；没有可选目标时返回 false。</summary>
    public static Task<bool> CultivateFromHand(PlayerChoiceContext ctx, Player player, AbstractModel source, int extraTurns = 0)
        => PlantFromHand(ctx, player, source, extraTurns, harvestImmediately: false);

    /// <summary>栽培一张手牌，并把它的若干复制一并放进栽培区。</summary>
    public static Task<bool> CultivateWithCopies(PlayerChoiceContext ctx, Player player, AbstractModel source, int extraCopies, int extraTurns = 0)
        => PlantFromHand(ctx, player, source, extraTurns, harvestImmediately: false, extraCopies);

    /// <summary>栽培并立即收获这一次种下的牌（移栽）。</summary>
    public static Task<bool> CultivateNow(PlayerChoiceContext ctx, Player player, AbstractModel source)
        => PlantFromHand(ctx, player, source, extraTurns: 0, harvestImmediately: true);

    private static async Task<bool> PlantFromHand(PlayerChoiceContext ctx, Player player, AbstractModel source, int extraTurns, bool harvestImmediately, int extraCopies = 0)
    {
        if (!CultivateFlags.CanCultivate(player))
        {
            Log.Info("[Cultivate] cannot cultivate this turn (树液)");
            return false;
        }

        var hand = player.PlayerCombatState?.Hand;
        if (hand is null || hand.Cards.Count == 0)
        {
            Log.Info("[Cultivate] no cultivable card in hand");
            return false;
        }

        var candidates = hand.Cards.ToList();
        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_CULTIVATE_HAND_PROMPT"), 1)
        {
            Cancelable = false,
            RequireManualConfirmation = false
        };

        var selected = await CardSelectCmd.FromHand(ctx, player, prefs, c => candidates.Contains(c), source);
        var target = selected?.FirstOrDefault();

        if (target is null)
        {
            Log.Info("[Cultivate] nothing selected");
            return false;
        }

        return await PlantCard(ctx, player, target, hand, extraTurns, harvestImmediately, extraCopies);
    }

    // ---------- 事件通知 ----------

    private static async Task NotifyCultivated(PlayerChoiceContext ctx, Player player)
    {
        ViridisMotion.Play(player, ViridisMotion.Cultivate);
        foreach (var p in player.Creature.Powers.OfType<CultivatePowerBase>().ToList())
        {
            try
            {
                await p.OnCultivated(ctx, player);
            }
            catch (Exception e)
            {
                Log.Error($"[Cultivate] {p.GetType().Name}.OnCultivated failed: {e.Message}");
            }
        }
    }

    private static async Task NotifyHarvested(PlayerChoiceContext ctx, Player player, CardModel card)
    {
        ViridisMotion.Play(player, ViridisMotion.Harvest);
        player.Creature.GetPower<FusionCultivateFieldPower>()?.RegisterHarvest();
        if (HypeSystem.IsInKaoziStance(player))
            HypeSystem.Add(player, HypeSystem.EffectiveKaoziLevel(player));

        foreach (var p in player.Creature.Powers.OfType<CultivatePowerBase>().ToList())
        {
            try
            {
                await p.OnHarvested(ctx, player, card);
            }
            catch (Exception e)
            {
                Log.Error($"[Cultivate] {p.GetType().Name}.OnHarvested failed: {e.Message}");
            }
        }

        if (player.Relics.OfType<FusionHarvestCharm>().FirstOrDefault() is { } charm)
            await charm.OnHarvested(player);
    }

    // ---------- 库数 / 生长 / 清库 ----------

    /// <summary>栽培牌库中的牌数（无上限）。</summary>
    public static int PileCount(Player player)
        => player.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending.Count ?? 0;

    /// <summary>生长 N：所有栽培牌剩余回合 -N，到 0 立即收获。</summary>
    public static Task Grow(PlayerChoiceContext ctx, Player player, int n)
        => Grow(ctx, player, n, cultivatedOnTurn: null);

    public static Task GrowCultivatedThisTurn(PlayerChoiceContext ctx, Player player, int n)
        => player.PlayerCombatState is { } combat
            ? Grow(ctx, player, n, combat.TurnNumber)
            : Task.CompletedTask;

    private static async Task Grow(PlayerChoiceContext ctx, Player player, int n, int? cultivatedOnTurn)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return;

        var crops = power.Pending.Where(p => !p.Permanent &&
            (cultivatedOnTurn is null || p.CultivatedOnTurn == cultivatedOnTurn));
        foreach (var p in crops)
            p.TurnsLeft = Math.Max(0, p.TurnsLeft - n);

        Log.Info($"[Cultivate] grow {n} -> {string.Join(", ", power.Pending.Select(p => $"{p.Title}:{p.TurnsLeft}"))}");

        await HarvestReady(ctx, player, power, crops);
    }

    /// <summary>把所有栽培牌的剩余回合设为指定值。</summary>
    public static async Task SetAllTurns(PlayerChoiceContext ctx, Player player, int turns)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return;

        foreach (var p in power.Pending.Where(p => !p.Permanent))
            p.TurnsLeft = Math.Max(0, turns);

        await HarvestAll(ctx, player, power);
        CultivatePileUI.Refresh(player);
    }

    /// <summary>令栽培区所有牌枯萎（不收获、不返还原卡），返回枯萎的张数。</summary>
    public static async Task<int> WitherAll(PlayerChoiceContext ctx, Player player)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return 0;

        var removed = power.Pending.ToList();
        power.Pending.Clear();
        CultivatePileUI.Refresh(player);
        Log.Info($"[Cultivate] withered all ({removed.Count} cards)");

        foreach (var planting in removed)
            await NotifyWithered(ctx, player, planting);

        CultivatePileUI.Refresh(player);
        return removed.Count;
    }

    /// <summary>枯萎：把一张栽培牌移出栽培区，不收获，也不返还原卡。不指定目标时随机移除一张。</summary>
    public static async Task<bool> Wither(PlayerChoiceContext ctx, Player player, Planting? target = null)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return false;

        var planting = target ?? power.Pending[player.RunState.Rng.CombatCardSelection.NextInt(power.Pending.Count)];
        if (!power.Pending.Remove(planting))
            return false;

        CultivatePileUI.Refresh(player);
        Log.Info($"[Cultivate] withered {planting.Title}");
        await NotifyWithered(ctx, player, planting);
        CultivatePileUI.Refresh(player);
        return true;
    }

    private static async Task NotifyWithered(PlayerChoiceContext ctx, Player player, Planting planting)
    {
        if (HypeSystem.IsInHaterStance(player))
        {
            int stacks = HypeSystem.EffectiveAntiStompLevel(player);
            if (await PowerCmd.Apply<FusionTempStrengthPower>(ctx, player.Creature, stacks, player.Creature, null) is not null)
                LeafCompanion.Dive(player);
        }
        foreach (var p in player.Creature.Powers.OfType<CultivatePowerBase>().ToList())
        {
            try
            {
                await p.OnWithered(ctx, player, planting);
            }
            catch (Exception e)
            {
                Log.Error($"[Cultivate] {p.GetType().Name}.OnWithered failed: {e.Message}");
            }
        }
    }

    /// <summary>
    /// 枯萎 X 以：栽培区有大于 X 张牌时须选择 X 张枯萎；仅有 X 张时自动枯萎全部；
    /// 无牌或不足 X 张时不执行任何枯萎并返回空列表。
    /// </summary>
    public static async Task<List<Planting>> WitherExactAndReturn(
        PlayerChoiceContext ctx,
        Player player,
        int count,
        string promptKey = "VIRIDIS_CARD_FUSION_WITHER_PROMPT")
    {
        var result = new List<Planting>();
        if (count <= 0)
            return result;

        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count < count)
            return result;

        List<Planting> targets;
        if (power.Pending.Count == count)
        {
            targets = power.Pending.ToList();
        }
        else
        {
            targets = await SelectPlantings(ctx, player, promptKey, count);
            if (targets.Count < count)
                return result;
        }

        foreach (var target in targets)
        {
            if (await Wither(ctx, player, target))
                result.Add(target);
        }

        return result;
    }

    /// <summary>
    /// 枯萎 X 以：栽培区有大于 X 张牌时须选择 X 张枯萎；仅有 X 张时自动枯萎全部；
    /// 无牌或不足 X 张时不执行任何枯萎并返回 false（调用方后续效果亦不生效）。
    /// </summary>
    public static async Task<bool> WitherExact(
        PlayerChoiceContext ctx,
        Player player,
        int count,
        string promptKey = "VIRIDIS_CARD_FUSION_WITHER_PROMPT")
    {
        var withered = await WitherExactAndReturn(ctx, player, count, promptKey);
        return withered.Count == count && count > 0;
    }

    /// <summary>从栽培区选择一张牌；返回 null 表示没有可选牌或玩家取消。</summary>
    public static async Task<Planting?> SelectPlanting(PlayerChoiceContext ctx, Player player, string promptKey)
    {
        var chosen = await SelectPlantings(ctx, player, promptKey, 1);
        return chosen.FirstOrDefault();
    }

    /// <summary>从栽培区选择指定数量的牌；返回实际选中的列表。</summary>
    public static async Task<List<Planting>> SelectPlantings(
        PlayerChoiceContext ctx,
        Player player,
        string promptKey,
        int count)
    {
        var result = new List<Planting>();
        if (count <= 0)
            return result;

        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return result;

        var pairs = new List<(Planting Planting, CardModel Card)>();
        foreach (var planting in power.Pending.ToList())
        {
            var canonical = ModelDb.GetByIdOrNull<CardModel>(planting.SourceId);
            if (canonical is null)
                continue;

            var display = player.RunState.CreateCard(canonical, player);
            if (planting.Upgraded && display.IsUpgradable)
            {
                display.UpgradeInternal();
                display.FinalizeUpgradeInternal();
            }

            pairs.Add((planting, display));
        }

        if (pairs.Count == 0)
            return result;

        int selectCount = Math.Min(count, pairs.Count);
        var prefs = new CardSelectorPrefs(new LocString("cards", promptKey), selectCount)
        {
            Cancelable = false,
            RequireManualConfirmation = false
        };
        var selected = await CardSelectCmd.FromSimpleGrid(ctx, pairs.Select(pair => pair.Card).ToList(), player, prefs);
        foreach (var chosen in selected)
        {
            foreach (var pair in pairs)
            {
                if (ReferenceEquals(pair.Card, chosen))
                {
                    result.Add(pair.Planting);
                    break;
                }
            }
        }

        return result;
    }

    /// <summary>把栽培牌库中所有牌的剩余回合 +n（延缓）。</summary>
    public static async Task DelayAll(PlayerChoiceContext ctx, Player player, int n)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return;

        foreach (var p in power.Pending.Where(p => !p.Permanent))
            p.TurnsLeft += n;

        CultivatePileUI.Refresh(player);
        Log.Info($"[Cultivate] delay {n} -> {string.Join(", ", power.Pending.Select(p => $"{p.Title}:{p.TurnsLeft}"))}");
        await Task.CompletedTask;
    }

    /// <summary>把栽培牌库中所有牌的剩余回合减半（向上取整）。</summary>
    public static async Task HalveAll(PlayerChoiceContext ctx, Player player)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return;

        foreach (var p in power.Pending.Where(p => !p.Permanent))
            p.TurnsLeft = (int)Math.Ceiling(p.TurnsLeft / 2.0);

        await HarvestAll(ctx, player, power);
        CultivatePileUI.Refresh(player);
    }

    /// <summary>复制栽培牌库中的一张，复制品剩余回合为 1。</summary>
    public static int DuplicateOne(Player player)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return 0;

        var candidates = power.Pending.Where(p => !p.Permanent).ToList();
        if (candidates.Count == 0)
            return 0;

        var src = candidates[player.RunState.Rng.CombatCardSelection.NextInt(candidates.Count)];
        var copy = new Planting(src.SourceId, src.TargetRarity, 1, src.Count, src.SourceRarity, src.Upgraded, src.Title)
        {
            TargetedHarvestId = src.TargetedHarvestId
        };
        power.Pending.Add(copy);
        CultivatePileUI.Refresh(player);
        Log.Info($"[Cultivate] duplicated {src.Title}, turns=1");
        return 1;
    }

    /// <summary>从栽培区选择任意数量（0..全部）的牌。</summary>
    public static async Task<List<Planting>> SelectPlantingsAny(
        PlayerChoiceContext ctx,
        Player player,
        string promptKey)
    {
        var result = new List<Planting>();
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return result;

        var pairs = new List<(Planting Planting, CardModel Card)>();
        foreach (var planting in power.Pending.ToList())
        {
            var canonical = ModelDb.GetByIdOrNull<CardModel>(planting.SourceId);
            if (canonical is null)
                continue;

            var display = player.RunState.CreateCard(canonical, player);
            if (planting.Upgraded && display.IsUpgradable)
            {
                display.UpgradeInternal();
                display.FinalizeUpgradeInternal();
            }

            pairs.Add((planting, display));
        }

        if (pairs.Count == 0)
            return result;

        var prefs = new CardSelectorPrefs(new LocString("cards", promptKey), 0, pairs.Count)
        {
            Cancelable = true,
            RequireManualConfirmation = true
        };
        var selected = await CardSelectCmd.FromSimpleGrid(ctx, pairs.Select(pair => pair.Card).ToList(), player, prefs);
        foreach (var chosen in selected)
        {
            foreach (var pair in pairs)
            {
                if (ReferenceEquals(pair.Card, chosen))
                {
                    result.Add(pair.Planting);
                    break;
                }
            }
        }

        return result;
    }

    /// <summary>向栽培区添加指定牌的复制品，每个复制品的剩余回合数 = 原剩余回合 + extraTurns。</summary>
    public static int DuplicatePlantings(Player player, IEnumerable<Planting> targets, int extraTurns)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null)
            return 0;

        int added = 0;
        foreach (var src in targets)
        {
            var copy = new Planting(src.SourceId, src.TargetRarity, src.X, src.Count, src.SourceRarity, src.Upgraded, src.Title)
            {
                TargetedHarvestId = src.TargetedHarvestId,
                Permanent = src.Permanent,
                StoredBlock = src.StoredBlock,
                StoredDamage = src.StoredDamage,
                Card = src.Card,
                TurnsLeft = src.Permanent ? int.MaxValue : Math.Max(1, src.TurnsLeft + extraTurns)
            };
            power.Pending.Add(copy);
            added++;
        }

        if (added > 0)
            CultivatePileUI.Refresh(player);

        return added;
    }

    /// <summary>从弃牌堆选一张牌栽培。</summary>
    public static async Task<bool> CultivateFromDiscardPile(PlayerChoiceContext ctx, Player player, AbstractModel source)
    {
        if (!CultivateFlags.CanCultivate(player))
            return false;

        var pile = player.PlayerCombatState?.DiscardPile;
        if (pile is null || pile.Cards.Count == 0)
            return false;

        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_CULTIVATE_DISCARD_PROMPT"), 1)
        {
            Cancelable = false,
            RequireManualConfirmation = false
        };

        var selected = await CardSelectCmd.FromCombatPile(ctx, pile, player, prefs);
        var target = selected?.FirstOrDefault();
        if (target is null)
            return false;

        return await PlantCard(ctx, player, target, pile);
    }

    /// <summary>从抽牌堆选一张牌栽培。</summary>
    public static async Task<bool> CultivateFromDrawPile(PlayerChoiceContext ctx, Player player, AbstractModel source)
    {
        if (!CultivateFlags.CanCultivate(player))
            return false;

        var pile = player.PlayerCombatState?.DrawPile;
        if (pile is null || pile.Cards.Count == 0)
            return false;

        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_CULTIVATE_TEST.select_prompt"), 1)
        {
            Cancelable = false,
            RequireManualConfirmation = false
        };

        var selected = await CardSelectCmd.FromCombatPile(ctx, pile, player, prefs);
        var target = selected?.FirstOrDefault();
        if (target is null)
            return false;

        return await PlantCard(ctx, player, target, pile);
    }

    /// <summary>从抽牌堆、手牌和弃牌堆中选牌栽培。</summary>
    /// <summary>将一张不在战斗牌堆中的复制牌按正常规则种入栽培区。</summary>
    public static async Task<bool> CultivateCopy(PlayerChoiceContext ctx, Player player, CardModel target)
    {
        if (!CultivateFlags.CanCultivate(player))
        {
            Log.Info("[Cultivate] copy blocked by FusionNoCultivatePower");
            return false;
        }

        int x = XOf(target);
        bool isAncient = target.Rarity == CardRarity.Ancient;
        var planting = new Planting(
            target.Id,
            TargetRarity(target.Rarity),
            x,
            isAncient ? 2 : 1,
            target.Rarity,
            target.IsUpgraded,
            PlantingTitle(target))
        {
            CultivatedOnTurn = player.PlayerCombatState?.TurnNumber,
            TargetedHarvestId = (target as CultivateCard)?.TargetedHarvestCardId
        };

        var fast = player.Creature?.GetPower<FusionNextCultivateFastPower>();
        if (fast is not null)
            planting.TurnsLeft = 1;
        if (target is CultivateCard { CultivatesPermanently: true } permanent)
        {
            planting.Permanent = true;
            planting.TurnsLeft = int.MaxValue;
            planting.Card = target;
            planting.StoredBlock = permanent.PermanentBlockValue;
            planting.StoredDamage = permanent.PermanentDamageValue;
        }

        var power = await GetOrApply(ctx, player, target);
        if (power is null)
            return false;

        power.Pending.Add(planting);
        if (fast is not null)
            await PowerCmd.Remove(fast);

        CultivatePileUI.Refresh(player);
        await NotifyCultivated(ctx, player);

        if (target is CultivateCard cultivatedCard)
            await cultivatedCard.OnCultivated(ctx, player);

        Log.Info($"[Cultivate] cultivated copy {target.Id} X={x} count={planting.Count}");
        return true;
    }

    public static async Task<int> CultivateFromAllPiles(PlayerChoiceContext ctx, Player player, AbstractModel source, int count)
    {
        if (!CultivateFlags.CanCultivate(player) || count <= 0)
            return 0;

        var state = player.PlayerCombatState;
        if (state is null)
            return 0;

        var cards = state.Hand.Cards
            .Concat(state.DrawPile.Cards)
            .Concat(state.DiscardPile.Cards)
            .ToList();
        if (cards.Count == 0)
            return 0;

        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_SUCKER_PROMPT"), Math.Min(count, cards.Count))
        {
            Cancelable = false,
            RequireManualConfirmation = false
        };
        var selected = await CardSelectCmd.FromSimpleGrid(ctx, cards, player, prefs);

        int done = 0;
        foreach (var card in selected.ToList())
        {
            if (card.Pile is not { IsCombatPile: true })
                continue;

            await Cultivate(ctx, player, card);
            done++;
        }
        return done;
    }

    /// <summary>连续栽培若干张手牌。</summary>
    public static async Task<int> CultivateMultiple(PlayerChoiceContext ctx, Player player, AbstractModel source, int count, int extraTurns = 0)
    {
        int done = 0;
        for (int i = 0; i < count; i++)
        {
            if (!await CultivateFromHand(ctx, player, source, extraTurns))
                break;
            done++;
        }
        return done;
    }

    public static Task Cultivate(PlayerChoiceContext ctx, Player player, CardModel target)
        => target.Pile is { IsCombatPile: true } pile
            ? PlantCard(ctx, player, target, pile)
            : Task.CompletedTask;

    private static async Task<bool> PlantCard(PlayerChoiceContext ctx, Player player, CardModel target,
        CardPile sourcePile, int extraTurns = 0, bool harvestImmediately = false, int extraCopies = 0)
    {
        try
        {
            if (!CultivateFlags.CanCultivate(player))
            {
                Log.Info("[Cultivate] blocked by FusionNoCultivatePower");
                return false;
            }

            // 永久栽培：不进收获倒计时，而是留在栽培区里
            if (target is CultivateCard { CultivatesPermanently: true } permanent)
            {
                var planted = await CultivatePermanent(
                    ctx,
                    player,
                    target,
                    sourcePile,
                    permanent.PermanentBlockValue,
                    permanent.PermanentDamageValue);
                if (planted)
                    for (int i = 0; i < extraCopies; i++)
                        await CultivateCopy(ctx, player, target);
                return planted;
            }

            int x = XOf(target);
            bool isAncient = target.Rarity == CardRarity.Ancient;

            var planting = new Planting(
                target.Id,
                TargetRarity(target.Rarity),
                x,
                isAncient ? 2 : 1,
                target.Rarity,
                target.IsUpgraded,
                PlantingTitle(target))
            {
                CultivatedOnTurn = player.PlayerCombatState?.TurnNumber,
                TargetedHarvestId = (target as CultivateCard)?.TargetedHarvestCardId
            };

            // 老树盘根：下一次栽培剩余回合为 1
            var fast = player.Creature?.GetPower<FusionNextCultivateFastPower>();
            if (fast is not null)
                planting.TurnsLeft = 1;

            var power = await GetOrApply(ctx, player, target);
            if (power is null)
            {
                Log.Error("[Cultivate] failed to get field power");
                return false;
            }

            if (!await TryRemoveTarget(player, target, sourcePile))
                return false;

            power.Pending.Add(planting);
            if (fast is not null)
                await PowerCmd.Remove(fast);
            CultivatePileUI.Refresh(player);
            await NotifyCultivated(ctx, player);

            if (target is CultivateCard cultivatedCard)
                await cultivatedCard.OnCultivated(ctx, player);

            // 分株：复制是真正独立种下的作物，各自在栽培区显示并独立倒计时。
            for (int i = 0; i < extraCopies; i++)
            {
                var copy = new Planting(
                    target.Id,
                    TargetRarity(target.Rarity),
                    x,
                    isAncient ? 2 : 1,
                    target.Rarity,
                    target.IsUpgraded,
                    PlantingTitle(target))
                {
                    CultivatedOnTurn = planting.CultivatedOnTurn,
                    TargetedHarvestId = planting.TargetedHarvestId
                };
                copy.TurnsLeft = planting.TurnsLeft;
                power.Pending.Add(copy);
                await NotifyCultivated(ctx, player);
                if (target is CultivateCard source)
                    await source.OnCultivated(ctx, player);
            }
            CultivatePileUI.Refresh(player);

            Log.Info($"[Cultivate] planted {target.Id} from {sourcePile.Type} X={x} count={planting.Count} copies={extraCopies}");
            // 栽培触发可能已收获或移除这株作物。
            if ((harvestImmediately || extraTurns != 0) && power.Pending.Contains(planting))
            {
                if (harvestImmediately)
                {
                    planting.TurnsLeft = 0;
                    await HarvestReady(ctx, player, power, [planting]);
                }
                else
                {
                    planting.TurnsLeft += extraTurns;
                    CultivatePileUI.Refresh(player);
                }
            }
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] plant failed: {e}");
            return false;
        }
    }

    /// <summary>
    /// 永久栽培：把牌移入栽培区并永久保留，不参与倒计时和收获。
    /// 直接打出不会调用这里；只有其它栽培效果命中带永久栽培的牌时才转换。
    /// </summary>
    public static async Task<bool> CultivatePermanent(
        PlayerChoiceContext ctx,
        Player player,
        CardModel target,
        decimal block,
        decimal damage)
        => target.Pile is { IsCombatPile: true } pile
            && await CultivatePermanent(ctx, player, target, pile, block, damage);

    private static async Task<bool> CultivatePermanent(
        PlayerChoiceContext ctx,
        Player player,
        CardModel target,
        CardPile sourcePile,
        decimal block,
        decimal damage)
    {
        try
        {
            if (!CultivateFlags.CanCultivate(player))
            {
                Log.Info("[Cultivate] blocked by FusionNoCultivatePower");
                return false;
            }

            var planting = new Planting(
                target.Id,
                null,
                1,
                1,
                target.Rarity,
                target.IsUpgraded,
                PlantingTitle(target))
            {
                Permanent = true,
                CultivatedOnTurn = player.PlayerCombatState?.TurnNumber,
                TurnsLeft = int.MaxValue,
                StoredBlock = block,
                StoredDamage = damage,
                Card = target,
            };

            var power = await GetOrApply(ctx, player, target);
            if (power is null)
            {
                Log.Error("[Cultivate] failed to get field power");
                return false;
            }

            if (!await TryRemoveTarget(player, target, sourcePile))
                return false;

            power.Pending.Add(planting);
            CultivatePileUI.Refresh(player);
            await NotifyCultivated(ctx, player);

            Log.Info($"[Cultivate] permanently planted {target.Id} from {sourcePile.Type} block={block} damage={damage}");
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] permanent plant failed: {e}");
            return false;
        }
    }

    private static async Task<bool> TryRemoveTarget(Player player, CardModel target, CardPile sourcePile)
    {
        if (target.Owner != player || target.Pile != sourcePile)
        {
            Log.Warn($"[Cultivate] {target.Id} is no longer eligible in {sourcePile.Type}");
            return false;
        }

        await CardPileCmd.RemoveFromCombat(target);
        if (target.Pile is null && target.HasBeenRemovedFromState)
            return true;

        Log.Error($"[Cultivate] {target.Id} did not leave combat (pile={target.Pile?.Type})");
        return false;
    }

    /// <summary>触发栽培区中所有永久栽培牌的效果。</summary>
    public static async Task TriggerPermanents(PlayerChoiceContext ctx, Player player, FusionCultivateFieldPower power)
    {
        foreach (var p in power.Pending.Where(p => p.Permanent).ToList())
        {
            try
            {
                await TriggerPermanent(ctx, player, p);
            }
            catch (Exception e)
            {
                Log.Error($"[Cultivate] permanent trigger failed: {e}");
            }
        }

        CultivatePileUI.Refresh(player);
    }

    private static async Task TriggerPermanent(PlayerChoiceContext ctx, Player player, Planting p)
    {
        await CreatureCmd.GainBlock(player.Creature, p.StoredBlock, BlockProps.card, null);

        var state = player.Creature.CombatState;
        if (state is not null && p.Card is not null)
        {
            await DamageCmd.Attack(p.StoredDamage)
                .FromCard(p.Card, null)
                .TargetingRandomOpponents(state)
                .WithHitFx("vfx/vfx_attack_slash")
                .Execute(ctx);
        }

        p.StoredBlock *= 2m;
        p.StoredDamage *= 2m;

        Log.Info($"[Cultivate] permanent trigger {p.Title}: block={p.StoredBlock / 2} damage={p.StoredDamage / 2} -> next {p.StoredBlock}/{p.StoredDamage}");
    }

    private static async Task<FusionCultivateFieldPower?> GetOrApply(PlayerChoiceContext ctx, Player player, CardModel source)
    {
        var existing = player.Creature.GetPower<FusionCultivateFieldPower>();
        if (existing is not null)
            return existing;

        // 用泛型 Apply 让引擎从 ModelDb 克隆实例；自己 new 会触发 DuplicateModelException
        await PowerCmd.Apply<FusionCultivateFieldPower>(ctx, player.Creature, 1m, player.Creature, source);
        return player.Creature.GetPower<FusionCultivateFieldPower>();
    }

    public static Task HarvestAll(PlayerChoiceContext ctx, Player player, FusionCultivateFieldPower power)
        => HarvestReady(ctx, player, power, power.Pending);

    private static async Task HarvestReady(PlayerChoiceContext ctx, Player player, FusionCultivateFieldPower power, IEnumerable<Planting> crops)
    {
        var harvestBonus = player.Creature?.GetPower<FusionFarmerFormPower>()?.Amount ?? 0;
        foreach (var p in crops.Where(p => !p.Permanent && p.TurnsLeft <= 0).ToList())
        {
            // Keep the crop out of nested harvests until this attempt is complete.
            int index = power.Pending.IndexOf(p);
            if (index < 0)
                continue;
            power.Pending.RemoveAt(index);
            p.RemainingHarvest ??= p.Count + harvestBonus;
            while (p.RemainingHarvest > 0)
            {
                int before = p.RemainingHarvest.Value;
                try
                {
                    await HarvestOne(ctx, player, p);
                }
                catch (Exception e)
                {
                    Log.Error($"[Cultivate] harvest failed: {e}");
                }

                // A failed delivery must not spin or apply the yield bonus a second time.
                if (p.RemainingHarvest == before)
                {
                    power.Pending.Insert(Math.Min(index, power.Pending.Count), p);
                    break;
                }
            }
        }

        CultivatePileUI.Refresh(player);
    }

    private static async Task HarvestOne(PlayerChoiceContext ctx, Player player, Planting p)
    {
        var canonical = p.TargetedHarvestId is { } targetedId
            ? ModelDb.GetByIdOrNull<CardModel>(targetedId)
            : p.SourceRarity == CardRarity.Ancient
                ? ModelDb.GetByIdOrNull<CardModel>(p.SourceId)
                : Pick(player, p.TargetRarity, p.X, p.SourceRarity == CardRarity.Curse);

        if (canonical is null)
        {
            Log.Warn($"[Cultivate] empty pool: target={p.TargetRarity} X={p.X}");
            return;
        }

        Log.Info($"[Cultivate] step1 canonical = {canonical.Id}");

        // 不能用 ToMutable + CreateCloneForPlayer：规范卡的 CardScope 为 null，会 NRE
        // 正确做法是让战斗的 card scope 按规范卡创建实例
        var combat = player.Creature.CombatState;
        if (combat is null)
        {
            Log.Warn("[Cultivate] no combat state");
            return;
        }

        var card = combat.CreateCard(canonical, player);
        Log.Info($"[Cultivate] step2 created = {card?.Id} owner={(card?.Owner is null ? "null" : "ok")}");
        if (card is null) return;

        // 升级继承：被栽培的牌是升级版，收获的牌也是升级版
        if (p.Upgraded && !card.IsUpgraded)
        {
            try
            {
                CardCmd.Upgrade(card);
                Log.Info($"[Cultivate] inherited upgrade -> {card.Id} upgraded={card.IsUpgraded}");
            }
            catch (Exception e)
            {
                Log.Warn($"[Cultivate] upgrade inherit failed: {e.GetType().Name}");
            }
        }

        if (p.X > 1 && !card.EnergyCost.CostsX)
            card.EnergyCost.SetUntilPlayed(1, reduceOnly: true);

        // 手牌满则溢出到弃牌堆
        var hand = player.PlayerCombatState?.Hand;
        bool handHasRoom = hand is not null && hand.Cards.Count < CardPile.MaxCardsInHand;
        var dest = handHasRoom ? PileType.Hand : PileType.Discard;

        if (!handHasRoom)
            Log.Info($"[Cultivate] hand full ({hand?.Cards.Count}/{CardPile.MaxCardsInHand}) -> overflow to discard");

        try
        {
            var result = await CardPileCmd.AddGeneratedCardToCombat(card, dest, player);
            if (!result.success)
            {
                Log.Warn($"[Cultivate] delivery rejected: {card.Id}");
                return;
            }
        }
        catch
        {
            // A downstream hook may throw after the engine has already inserted the card.
            if (card.Pile is not null)
                p.RemainingHarvest--;
            throw;
        }
        // Commit the primary card before optional bonuses or listeners can throw.
        p.RemainingHarvest--;
        Log.Info($"[Cultivate] harvested {card.Id} (X={p.X}, target={p.TargetRarity}, pile={dest})");

        // 世界树：额外获得 1 张同稀有度的牌
        if (player.Creature?.GetPower<FusionWorldTreePower>() is not null)
        {
            bool statusExtra = canonical.Rarity == CardRarity.Status;
            var extra = Pick(player, canonical.Rarity, p.X, statusExtra) ?? Pick(player, canonical.Rarity, p.X, statusExtra);
            if (extra is not null && combat.CreateCard(extra, player) is { } extraCard)
            {
                await CardPileCmd.AddGeneratedCardToCombat(extraCard, PileType.Hand, player);
                Log.Info($"[Cultivate] world tree extra -> {extraCard.Id}");
            }
        }

        // 腐殖循环：收获的牌复制一张加入手牌
        if (player.Creature?.GetPower<FusionHumusCyclePower>() is not null)
        {
            if (combat.CreateCard(canonical, player) is { } copyCard)
            {
                await CardPileCmd.AddGeneratedCardToCombat(copyCard, PileType.Hand, player);
                Log.Info($"[Cultivate] humus cycle copy -> {copyCard.Id}");
            }
        }

        await NotifyHarvested(ctx, player, card);
    }

    /// <summary>收获候选池：按模组设置过滤牌池 1 / 牌池 2，以及是否允许获得多人专属卡；诅咒产出的状态改从所有状态牌里选。</summary>
    private static IEnumerable<CardModel> Pool(bool statusOnly)
    {
        if (statusOnly)
        {
            foreach (var c in ModelDb.CardPool<StatusCardPool>().AllCards)
                yield return c;

            yield break;
        }

        bool allowMp = ViridisSettings.AllowMultiplayerCardsInCultivate;
        foreach (var c in ModelDb.CardPool<ViridisCardPool>().AllCards)
        {
            if (!ViridisCardPoolConfig.IsInActivePool(c))
                continue;
            if (!allowMp && c.MultiplayerConstraint == CardMultiplayerConstraint.MultiplayerOnly)
                continue;

            yield return c;
        }
    }

    private static CardModel? Pick(Player player, CardRarity? rarity, int x, bool statusOnly)
    {
        // X 费可作材料，普通收获的同费池和回退池都只给固定费用的牌。
        var all = Pool(statusOnly).Where(c => c.Rarity == rarity && !c.EnergyCost.CostsX).ToList();

        // 先要求可生成，实在没有就放宽（原型期避免因为标志位导致空池）
        var generatable = all.Where(c => c.CanBeGeneratedInCombat).ToList();
        var source = generatable.Count > 0 ? generatable : all;

        var exact = source.Where(c => c.EnergyCost.Canonical == x).ToList();
        if (exact.Count > 0)
            return exact[player.RunState.Rng.CombatCardSelection.NextInt(exact.Count)];

        // 回退：从 X-1 开始逐级向下，只接受更低费用
        for (int fallbackCost = x - 1; fallbackCost >= 0; fallbackCost--)
        {
            var lower = source.Where(c => c.EnergyCost.Canonical == fallbackCost).ToList();
            if (lower.Count == 0)
                continue;

            Log.Info($"[Cultivate] no {rarity} card with cost {x}, falling back to cost {fallbackCost}");
            return lower[player.RunState.Rng.CombatCardSelection.NextInt(lower.Count)];
        }

        return null;
    }
}

public sealed class Planting
{
    public Planting(ModelId sourceId, CardRarity? targetRarity, int x, int count, CardRarity sourceRarity, bool upgraded = false, string title = "")
    {
        SourceId = sourceId;
        TargetRarity = targetRarity;
        X = x;
        Count = count;
        SourceRarity = sourceRarity;
        Upgraded = upgraded;
        Title = title;
        TurnsLeft = x;
    }

    public ModelId SourceId { get; }
    public CardRarity? TargetRarity { get; }
    public CardRarity SourceRarity { get; }
    public int X { get; }
    public int Count { get; }
    internal int? RemainingHarvest { get; set; }
    public bool Upgraded { get; }
    public string Title { get; }
    public int TurnsLeft { get; set; }

    /// <summary>被栽培时的玩家回合号；直接复制的作物没有栽培动作。</summary>
    public int? CultivatedOnTurn { get; init; }

    /// <summary>定向收获：若非 null，则成熟时固定收获该目标牌。</summary>
    public ModelId? TargetedHarvestId { get; init; }

    /// <summary>永久栽培：不参与倒计时和收获。</summary>
    public bool Permanent { get; set; }

    /// <summary>永久栽培当前使用的格挡值，每次触发后翻倍。</summary>
    public decimal StoredBlock { get; set; }

    /// <summary>永久栽培当前使用的伤害值，每次触发后翻倍。</summary>
    public decimal StoredDamage { get; set; }

    /// <summary>永久栽培对应的卡牌实例，用于伤害来源与卡面信息。</summary>
    public CardModel? Card { get; set; }
}
