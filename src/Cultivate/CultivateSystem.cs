using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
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
using Viridis.Powers;
using Viridis.Relics;
using Viridis.Hype;

namespace Viridis.Cultivate;

/// <summary>由栽培产物附魔实现的显式联动卡牌接口（用于嵌合体、回交种）。</summary>
public interface ILinkedCardEnchantment
{
    void SetLinkedCards(IReadOnlyList<(ModelId CardId, bool Upgraded)> cards);

    void SetLinkedCard(ModelId cardId, bool upgraded) => SetLinkedCards([(cardId, upgraded)]);
}

/// <summary>栽培产物等待施加的战斗内附魔规格（不可变记录，便于复制而不共享可变实例）。</summary>
public sealed record PendingEnchantmentSpec(
    ModelId EnchantmentId,
    decimal Amount,
    ModelId? LinkedCardId = null,
    bool LinkedCardUpgraded = false,
    IReadOnlyList<(ModelId CardId, bool Upgraded)>? LinkedCards = null)
{
    public static PendingEnchantmentSpec From<T>(
        decimal amount,
        ModelId? linkedCardId = null,
        bool linkedCardUpgraded = false,
        IReadOnlyList<(ModelId CardId, bool Upgraded)>? linkedCards = null) where T : EnchantmentModel
        => new(ModelDb.GetId(typeof(T)), amount, linkedCardId, linkedCardUpgraded, linkedCards);

    public EnchantmentModel? CreateMutableEnchantment()
    {
        var canonical = ModelDb.GetByIdOrNull<EnchantmentModel>(EnchantmentId);
        if (canonical is null)
            return null;

        var mutable = (EnchantmentModel)canonical.ToMutable();
        mutable.Amount = (int)Amount;
        if (mutable is ILinkedCardEnchantment linked)
        {
            if (LinkedCards is { Count: > 0 })
                linked.SetLinkedCards(LinkedCards);
            else if (LinkedCardId is { } linkedId)
                linked.SetLinkedCard(linkedId, LinkedCardUpgraded);
        }
        return mutable;
    }
}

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

    private sealed class HandCultivateBatch
    {
        public int Depth;
        public int MinCount;
        public int MaxCount;
        public PlayerChoiceContext? ChoiceContext;
        public AbstractModel? Source;
    }

    private static readonly Dictionary<Player, HandCultivateBatch> _handCultivateBatches = new();

    public static void ResetHandCultivateBatches() => _handCultivateBatches.Clear();

    public static void BeginHandCultivateBatch(Player? player)
    {
        if (player is null)
            return;

        if (!_handCultivateBatches.TryGetValue(player, out var batch))
        {
            batch = new HandCultivateBatch();
            _handCultivateBatches[player] = batch;
        }

        batch.Depth++;
    }

    public static void AbortHandCultivateBatch(Player? player)
    {
        if (player is null || !_handCultivateBatches.TryGetValue(player, out var batch))
            return;

        batch.Depth = Math.Max(0, batch.Depth - 1);
        if (batch.Depth == 0)
        {
            batch.MinCount = 0;
            batch.MaxCount = 0;
            batch.ChoiceContext = null;
            batch.Source = null;
            _handCultivateBatches.Remove(player);
        }
    }

    public static async Task EndAndFlushHandCultivateBatch(PlayerChoiceContext? preferredCtx, Player? player)
    {
        if (player is null || !_handCultivateBatches.TryGetValue(player, out var batch))
            return;

        batch.Depth = Math.Max(0, batch.Depth - 1);
        if (batch.Depth > 0)
            return;

        while (batch.MaxCount > 0)
        {
            int min = batch.MinCount;
            int max = batch.MaxCount;
            var ctx = preferredCtx ?? batch.ChoiceContext ?? new BlockingPlayerChoiceContext();
            var source = batch.Source
                ?? (AbstractModel?)player.Creature?.GetPower<FusionCultivateFieldPower>()
                ?? player.Character;

            batch.MinCount = 0;
            batch.MaxCount = 0;
            batch.ChoiceContext = null;
            batch.Source = null;

            await PlantRangeFromHand(ctx, player, source, min, max, extraTurns: 0);
        }

        if (batch.Depth == 0 && batch.MaxCount == 0)
            _handCultivateBatches.Remove(player);
    }

    /// <summary>立即结算当前批次中已累计的手牌栽培次数，不改变批次深度。</summary>
    public static async Task FlushHandCultivateBatchNow(PlayerChoiceContext? preferredCtx, Player? player)
    {
        if (player is null || !_handCultivateBatches.TryGetValue(player, out var batch))
            return;

        while (batch.MaxCount > 0)
        {
            int min = batch.MinCount;
            int max = batch.MaxCount;
            var ctx = preferredCtx ?? batch.ChoiceContext ?? new BlockingPlayerChoiceContext();
            var source = batch.Source
                ?? (AbstractModel?)player.Creature?.GetPower<FusionCultivateFieldPower>()
                ?? player.Character;

            batch.MinCount = 0;
            batch.MaxCount = 0;
            batch.ChoiceContext = null;
            batch.Source = null;

            await PlantRangeFromHand(ctx, player, source, min, max, extraTurns: 0);
        }
    }

    /// <summary>追加非强制手牌栽培机会（仅提升选卡上限，不提升下限）。</summary>
    public static async Task EnqueueOptionalHandCultivate(
        PlayerChoiceContext ctx,
        Player player,
        int count,
        AbstractModel? source = null)
    {
        if (count <= 0)
            return;

        if (!CultivateFlags.CanCultivate(player))
        {
            Log.Info("[Cultivate] optional cultivate skipped (树液)");
            return;
        }

        if (_handCultivateBatches.TryGetValue(player, out var batch) && batch.Depth > 0)
        {
            batch.MaxCount += count;
            batch.ChoiceContext ??= ctx;
            batch.Source ??= source;
            return;
        }

        var fallbackSource = source
            ?? (AbstractModel?)player.Creature?.GetPower<FusionCultivateFieldPower>()
            ?? player.Character;
        await PlantRangeFromHand(ctx, player, fallbackSource, minCount: 0, maxCount: count, extraTurns: 0);
    }

    /// <summary>弹出手牌选择并栽培选中的那张；处于合并批次时先累计次数统一选择。</summary>
    public static Task<bool> CultivateFromHand(PlayerChoiceContext ctx, Player player, AbstractModel source, int extraTurns = 0)
    {
        if (extraTurns == 0 && _handCultivateBatches.TryGetValue(player, out var batch) && batch.Depth > 0)
        {
            if (!CultivateFlags.CanCultivate(player))
            {
                Log.Info("[Cultivate] cannot cultivate this turn (树液)");
                return Task.FromResult(false);
            }

            batch.MinCount += 1;
            batch.MaxCount += 1;
            batch.ChoiceContext ??= ctx;
            batch.Source ??= source;
            return Task.FromResult(true);
        }

        return PlantFromHand(ctx, player, source, extraTurns, harvestImmediately: false);
    }

    /// <summary>栽培一张手牌，并把它的若干复制一并放进栽培区。</summary>
    public static Task<bool> CultivateWithCopies(PlayerChoiceContext ctx, Player player, AbstractModel source, int extraCopies, int extraTurns = 0)
        => PlantFromHand(ctx, player, source, extraTurns, harvestImmediately: false, extraCopies);

    /// <summary>栽培并立即收获这一次种下的牌（移栽）。</summary>
    public static Task<bool> CultivateNow(PlayerChoiceContext ctx, Player player, AbstractModel source)
        => PlantFromHand(ctx, player, source, extraTurns: 0, harvestImmediately: true);

    private static List<(Planting Planting, CardModel DisplayCard)> BuildReadyCultivatePairs(Player player)
    {
        var result = new List<(Planting Planting, CardModel DisplayCard)>();
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return result;

        foreach (var planting in power.Pending.ToList())
        {
            if (!planting.IsReady || planting.ReadyCard is null)
                continue;

            var display = CreateDisplayCard(player, planting);
            if (display is not null)
                result.Add((planting, display));
        }
        return result;
    }

    private static async Task<int> PlantRangeFromHand(
        PlayerChoiceContext ctx,
        Player player,
        AbstractModel source,
        int minCount,
        int maxCount,
        int extraTurns)
    {
        if (!CultivateFlags.CanCultivate(player))
        {
            Log.Info("[Cultivate] cannot cultivate this turn (树液)");
            return 0;
        }

        var hand = player.PlayerCombatState?.Hand;
        var handCards = hand?.Cards.ToList() ?? new List<CardModel>();
        var readyPairs = BuildReadyCultivatePairs(player);
        int totalCount = handCards.Count + readyPairs.Count;
        if (totalCount == 0 || maxCount <= 0)
        {
            Log.Info("[Cultivate] no cultivable card in hand or ready zone");
            return 0;
        }

        int clampedMax = Math.Min(maxCount, totalCount);
        int clampedMin = Math.Min(Math.Max(0, minCount), clampedMax);

        LocString prompt;
        if (clampedMin == clampedMax && clampedMax == 1)
        {
            prompt = new LocString("cards", "VIRIDIS_CARD_FUSION_CULTIVATE_HAND_PROMPT");
        }
        else if (clampedMin == clampedMax)
        {
            prompt = new LocString("cards", "VIRIDIS_CARD_FUSION_CULTIVATE_HAND_MULTI_PROMPT");
            prompt.Add("Count", clampedMax);
        }
        else if (clampedMin == 0)
        {
            prompt = new LocString("cards", "VIRIDIS_CARD_FUSION_CULTIVATE_HAND_UP_TO_PROMPT");
            prompt.Add("Max", clampedMax);
        }
        else
        {
            prompt = new LocString("cards", "VIRIDIS_CARD_FUSION_CULTIVATE_HAND_RANGE_PROMPT");
            prompt.Add("Min", clampedMin);
            prompt.Add("Max", clampedMax);
        }

        var prefs = new CardSelectorPrefs(prompt, clampedMin, clampedMax)
        {
            Cancelable = clampedMin == 0,
            RequireManualConfirmation = clampedMin != clampedMax || clampedMax > 1
        };

        IReadOnlyList<CardModel>? selected;
        if (readyPairs.Count == 0 && hand is not null)
        {
            selected = (await CardSelectCmd.FromHand(ctx, player, prefs, c => handCards.Contains(c), source))?.ToList();
        }
        else
        {
            var readyDisplayCards = readyPairs.Select(p => p.DisplayCard).ToList();
            var allCards = handCards.Concat(readyDisplayCards).ToList();
            CultivateTwoColumnSelectPatch.BeginSession(
                handCards,
                readyDisplayCards,
                "VIRIDIS_CULTIVATE_FUSION_SELECT.hand_column",
                "手牌",
                "VIRIDIS_CULTIVATE_FUSION_SELECT.ready_column",
                "待收获");
            try
            {
                selected = (await CardSelectCmd.FromSimpleGrid(ctx, allCards, player, prefs))?.ToList();
            }
            finally
            {
                CultivateTwoColumnSelectPatch.ClearSession();
            }
        }

        if (selected is null)
            return 0;

        int planted = 0;
        foreach (var card in selected)
        {
            var readyMatch = readyPairs.FirstOrDefault(p => ReferenceEquals(p.DisplayCard, card));
            if (readyMatch.Planting is not null)
            {
                if (await PlantReadyPlanting(ctx, player, readyMatch.Planting, extraTurns, harvestImmediately: false, extraCopies: 0))
                    planted++;
                continue;
            }

            if (hand is null || card.Pile != hand)
                continue;
            if (await PlantCard(ctx, player, card, hand, extraTurns, harvestImmediately: false, extraCopies: 0))
                planted++;
        }

        return planted;
    }

    private static async Task<bool> PlantFromHand(PlayerChoiceContext ctx, Player player, AbstractModel source, int extraTurns, bool harvestImmediately, int extraCopies = 0)
    {
        if (!CultivateFlags.CanCultivate(player))
        {
            Log.Info("[Cultivate] cannot cultivate this turn (树液)");
            return false;
        }

        var hand = player.PlayerCombatState?.Hand;
        var handCards = hand?.Cards.ToList() ?? new List<CardModel>();
        var readyPairs = BuildReadyCultivatePairs(player);
        if (handCards.Count == 0 && readyPairs.Count == 0)
        {
            Log.Info("[Cultivate] no cultivable card in hand or ready zone");
            return false;
        }

        var prefs = new CardSelectorPrefs(new LocString("cards", "VIRIDIS_CARD_FUSION_CULTIVATE_HAND_PROMPT"), 1)
        {
            Cancelable = false,
            RequireManualConfirmation = false
        };

        CardModel? target;
        if (readyPairs.Count == 0 && hand is not null)
        {
            var selected = await CardSelectCmd.FromHand(ctx, player, prefs, c => handCards.Contains(c), source);
            target = selected?.FirstOrDefault();
        }
        else
        {
            var readyDisplayCards = readyPairs.Select(p => p.DisplayCard).ToList();
            var allCards = handCards.Concat(readyDisplayCards).ToList();
            CultivateTwoColumnSelectPatch.BeginSession(
                handCards,
                readyDisplayCards,
                "VIRIDIS_CULTIVATE_FUSION_SELECT.hand_column",
                "手牌",
                "VIRIDIS_CULTIVATE_FUSION_SELECT.ready_column",
                "待收获");
            try
            {
                var selected = await CardSelectCmd.FromSimpleGrid(ctx, allCards, player, prefs);
                target = selected?.FirstOrDefault();
            }
            finally
            {
                CultivateTwoColumnSelectPatch.ClearSession();
            }
        }

        if (target is null)
        {
            Log.Info("[Cultivate] nothing selected");
            return false;
        }

        var readyMatch = readyPairs.FirstOrDefault(p => ReferenceEquals(p.DisplayCard, target));
        if (readyMatch.Planting is not null)
            return await PlantReadyPlanting(ctx, player, readyMatch.Planting, extraTurns, harvestImmediately, extraCopies);

        if (hand is null)
            return false;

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

    /// <summary>当前栽培区中处于待收获状态的牌数。</summary>
    public static int ReadyCount(Player? player)
        => player?.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending.Count(p => p.IsReady) ?? 0;

    /// <summary>栽培区中可被附魔（非永久、栽培中或已生成待收获卡）的牌数。</summary>
    public static int EnchantablePileCount(Player player)
        => player.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending
            .Count(p => !p.Permanent && (!p.IsReady || p.ReadyCard is not null)) ?? 0;

    /// <summary>当前是否因手牌中的《忘记浇水！》而禁止收获。</summary>
    public static bool IsHarvestBlocked(Player? player)
        => player?.PlayerCombatState?.Hand.Cards.Any(c => c is ForgotToWater) == true;

    /// <summary>为非永久栽培项设置（并覆盖）待施加的战斗内附魔。</summary>
    public static void SetPendingEnchantment(Planting? planting, PendingEnchantmentSpec? spec)
    {
        if (planting is null || planting.Permanent)
            return;

        planting.PendingEnchantment = spec;
    }

    /// <summary>在战斗中为一张卡牌安全施加附魔（覆盖已有附魔，若新附魔不合法则无损恢复旧附魔）。</summary>
    public static void ApplyCombatEnchantment(CardModel card, PendingEnchantmentSpec spec)
    {
        var enchantment = spec.CreateMutableEnchantment();
        if (enchantment is null)
            return;

        var previous = card.Enchantment;
        var previousAmount = previous?.Amount ?? 0;
        if (previous is not null)
            CardCmd.ClearEnchantment(card);

        if (enchantment.CanEnchant(card))
        {
            CardCmd.Enchant(enchantment, card, spec.Amount);
            return;
        }

        if (previous is not null)
        {
            try
            {
                var restore = (EnchantmentModel)previous.ToMutable();
                if (restore.CanEnchant(card))
                    CardCmd.Enchant(restore, card, previousAmount);
            }
            catch
            {
                // Keep card clean if previous enchantment cannot be re-applied.
            }
        }
    }

    /// <summary>对栽培项施加附魔：栽培中则写入待施加规格，待收获则直接对产物卡本身生效。</summary>
    public static void ApplyEnchantmentToPlanting(Player player, Planting planting, PendingEnchantmentSpec spec)
    {
        if (planting.Permanent)
            return;

        if (planting.IsReady && planting.ReadyCard is { } readyCard)
        {
            try
            {
                ApplyCombatEnchantment(readyCard, spec);
                Log.Info($"[Cultivate] applied enchantment {spec.EnchantmentId} directly to ready card {readyCard.Id}");
            }
            catch (Exception e)
            {
                Log.Warn($"[Cultivate] apply enchantment to ready card failed: {e.Message}");
            }
        }
        else
        {
            SetPendingEnchantment(planting, spec);
        }

        CultivatePileUI.Refresh(player);
    }

    /// <summary>使本回合内所有当前待收获牌的首次打出耗能变为 0（表观遗传）。</summary>
    public static void ApplyEpigeneticsToReadyCards(Player player)
    {
        var field = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (field is null)
            return;

        foreach (var p in field.Pending)
        {
            if (p.IsReady && p.ReadyCard is { } card && !card.EnergyCost.CostsX)
                card.EnergyCost.SetUntilPlayed(0, reduceOnly: true);
        }

        CultivatePileUI.Refresh(player);
    }

    /// <summary>回合结束时若无法收获（如手牌中有《忘记浇水！》），使所有待收获牌枯萎。</summary>
    public static async Task WitherReadyCards(
        PlayerChoiceContext ctx,
        Player player,
        FusionCultivateFieldPower power)
    {
        var readyList = power.Pending.Where(p => p.IsReady).ToList();
        if (readyList.Count == 0)
            return;

        foreach (var p in readyList)
            power.Pending.Remove(p);

        CultivatePileUI.Refresh(player);
        Log.Info($"[Cultivate] withered {readyList.Count} ready cards due to ForgotToWater");

        foreach (var p in readyList)
            await NotifyWithered(ctx, player, p);

        CultivatePileUI.Refresh(player);
    }

    /// <summary>生长 N：所有栽培牌剩余回合 -N，到 0 立即变为待收获。</summary>
    public static Task<int> Grow(PlayerChoiceContext ctx, Player player, int n)
        => Grow(ctx, player, n, cultivatedOnTurn: null);

    public static Task<int> GrowCultivatedThisTurn(PlayerChoiceContext ctx, Player player, int n)
        => player.PlayerCombatState is { } combat
            ? Grow(ctx, player, n, combat.TurnNumber)
            : Task.FromResult(0);

    private static async Task<int> Grow(PlayerChoiceContext ctx, Player player, int n, int? cultivatedOnTurn)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return 0;

        var crops = power.Pending.Where(p => !p.Permanent && !p.IsReady &&
            (cultivatedOnTurn is null || p.CultivatedOnTurn == cultivatedOnTurn)).ToList();
        foreach (var p in crops)
            p.TurnsLeft = Math.Max(0, p.TurnsLeft - n);

        Log.Info($"[Cultivate] grow {n} -> {string.Join(", ", power.Pending.Select(p => $"{p.Title}:{(p.IsReady ? "READY" : p.TurnsLeft.ToString())}"))}");

        return await MatureReady(ctx, player, power, crops);
    }

    /// <summary>把所有未就绪的栽培牌剩余回合设为指定值。</summary>
    public static async Task SetAllTurns(PlayerChoiceContext ctx, Player player, int turns)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return;

        foreach (var p in power.Pending.Where(p => !p.Permanent && !p.IsReady))
            p.TurnsLeft = Math.Max(0, turns);

        await MatureAll(ctx, player, power);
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
            var display = CreateDisplayCard(player, planting);
            if (display is null)
                continue;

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

        foreach (var p in power.Pending.Where(p => !p.Permanent && !p.IsReady))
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

        foreach (var p in power.Pending.Where(p => !p.Permanent && !p.IsReady))
            p.TurnsLeft = (int)Math.Ceiling(p.TurnsLeft / 2.0);

        await MatureAll(ctx, player, power);
        CultivatePileUI.Refresh(player);
    }

    /// <summary>从栽培区选择一张可附魔牌（栽培中与待收获分为两列展示）；返回 null 表示无可选牌或取消。</summary>
    public static async Task<Planting?> SelectEnchantablePlanting(
        PlayerChoiceContext ctx,
        Player player,
        string promptKey)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return null;

        var growingPairs = new List<(Planting Planting, CardModel Card)>();
        var readyPairs = new List<(Planting Planting, CardModel Card)>();

        foreach (var planting in power.Pending.ToList())
        {
            if (planting.Permanent)
                continue;
            if (planting.IsReady && planting.ReadyCard is null)
                continue;

            var display = CreateDisplayCard(player, planting);
            if (display is null)
                continue;

            if (planting.IsReady)
                readyPairs.Add((planting, display));
            else
                growingPairs.Add((planting, display));
        }

        if (growingPairs.Count == 0 && readyPairs.Count == 0)
            return null;

        var allPairs = growingPairs.Concat(readyPairs).ToList();
        var prefs = new CardSelectorPrefs(new LocString("cards", promptKey), 1)
        {
            Cancelable = false,
            RequireManualConfirmation = false
        };

        CultivateTwoColumnSelectPatch.BeginSession(
            growingPairs.Select(x => x.Card).ToList(),
            readyPairs.Select(x => x.Card).ToList());
        IReadOnlyList<CardModel> selected;
        try
        {
            selected = (await CardSelectCmd.FromSimpleGrid(ctx, allPairs.Select(x => x.Card).ToList(), player, prefs))?.ToList() ?? [];
        }
        finally
        {
            CultivateTwoColumnSelectPatch.ClearSession();
        }

        var chosen = selected.FirstOrDefault();
        if (chosen is null)
            return null;

        foreach (var pair in allPairs)
        {
            if (ReferenceEquals(pair.Card, chosen))
                return pair.Planting;
        }

        return null;
    }

    /// <summary>复制栽培牌库中的一张，复制品剩余回合为 1。</summary>
    public static int DuplicateOne(Player player)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null || power.Pending.Count == 0)
            return 0;

        var candidates = power.Pending.Where(p => !p.Permanent && !p.IsReady).ToList();
        if (candidates.Count == 0)
            return 0;

        var src = candidates[player.RunState.Rng.CombatCardSelection.NextInt(candidates.Count)];
        var copy = new Planting(src.SourceId, src.TargetRarity, 1, src.Count, src.SourceRarity, src.Upgraded, src.Title)
        {
            SourceUpgraded = src.SourceUpgraded,
            UpgradeLevel = src.UpgradeLevel,
            TargetedHarvestId = src.TargetedHarvestId,
            PendingEnchantment = src.PendingEnchantment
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
            var display = CreateDisplayCard(player, planting);
            if (display is null)
                continue;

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

    private static CardModel? CreateDisplayCard(Player player, Planting planting)
    {
        if (planting.IsReady && planting.ReadyCard is { } readyCard)
        {
            var readyCanonical = ModelDb.GetByIdOrNull<CardModel>(readyCard.Id);
            if (readyCanonical is not null)
            {
                var displayReady = player.RunState.CreateCard(readyCanonical, player);
                for (int lvl = 0; lvl < readyCard.CurrentUpgradeLevel && displayReady.IsUpgradable; lvl++)
                {
                    displayReady.UpgradeInternal();
                    displayReady.FinalizeUpgradeInternal();
                }

                if (!displayReady.EnergyCost.CostsX)
                    displayReady.EnergyCost.SetUntilPlayed(1, reduceOnly: true);

                if (!readyCard.EnergyCost.CostsX && readyCard.EnergyCost.GetAmountToSpend() == 0)
                    displayReady.EnergyCost.SetUntilPlayed(0, reduceOnly: true);

                if (readyCard.Enchantment is { } existingEnch)
                {
                    try
                    {
                        var clonedEnch = (EnchantmentModel)existingEnch.ToMutable();
                        if (clonedEnch.CanEnchant(displayReady))
                            CardCmd.Enchant(clonedEnch, displayReady, existingEnch.Amount);
                    }
                    catch
                    {
                        // Preview only
                    }
                }

                return displayReady;
            }
        }

        var canonical = ModelDb.GetByIdOrNull<CardModel>(planting.SourceId);
        if (canonical is null)
            return null;

        var display = player.RunState.CreateCard(canonical, player);
        int targetLevel = Math.Max(planting.Upgraded ? 1 : 0, planting.UpgradeLevel);
        for (int lvl = 0; lvl < targetLevel && display.IsUpgradable; lvl++)
        {
            display.UpgradeInternal();
            display.FinalizeUpgradeInternal();
        }

        if (planting.PendingEnchantment is { } pendingEnch)
        {
            try
            {
                ApplyCombatEnchantment(display, pendingEnch);
            }
            catch
            {
                // Preview only
            }
        }

        return display;
    }

    /// <summary>向栽培区添加指定牌的复制品；生长中复制品的剩余回合数 = 原剩余回合 + extraTurns。</summary>
    public static int DuplicatePlantings(Player player, IEnumerable<Planting> targets, int extraTurns)
    {
        var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (power is null)
            return 0;

        int added = 0;
        var combat = player.Creature?.CombatState;
        foreach (var src in targets)
        {
            if (src.IsReady && src.ReadyCard is { } readyCard)
            {
                CardModel? clone = null;
                if (combat is not null && ModelDb.GetByIdOrNull<CardModel>(readyCard.Id) is { } canonical)
                {
                    clone = combat.CreateCard(canonical, player);
                    if (readyCard.IsUpgraded && !clone.IsUpgraded && clone.IsUpgradable)
                    {
                        try
                        {
                            CardCmd.Upgrade(clone, MegaCrit.Sts2.Core.Nodes.CommonUi.CardPreviewStyle.None);
                        }
                        catch (Exception e)
                        {
                            Log.Warn($"[Cultivate] ready clone upgrade failed: {e.GetType().Name}");
                        }
                    }

                    if (!clone.EnergyCost.CostsX)
                        clone.EnergyCost.SetUntilPlayed(1, reduceOnly: true);

                    if (player.Creature?.GetPower<FusionEpigeneticsPower>() is not null && !clone.EnergyCost.CostsX)
                        clone.EnergyCost.SetUntilPlayed(0, reduceOnly: true);

                    if (readyCard.Enchantment is { } srcEnch)
                    {
                        try
                        {
                            var clonedEnch = (EnchantmentModel)srcEnch.ToMutable();
                            if (clonedEnch.CanEnchant(clone))
                                CardCmd.Enchant(clonedEnch, clone, srcEnch.Amount);
                        }
                        catch (Exception e)
                        {
                            Log.Warn($"[Cultivate] ready clone enchantment copy failed: {e.GetType().Name}");
                        }
                    }

                    RegisterReadyCardForCombat(player, clone);
                }

                if (clone is null)
                    continue;

                power.Pending.Add(new Planting(src.SourceId, src.TargetRarity, src.X, 1, src.SourceRarity, clone.IsUpgraded, PlantingTitle(clone))
                {
                    SourceUpgraded = src.SourceUpgraded,
                    IsReady = true,
                    TurnsLeft = 0,
                    ReadyCard = clone,
                    CultivatedOnTurn = src.CultivatedOnTurn,
                    TargetedHarvestId = src.TargetedHarvestId,
                    PendingEnchantment = src.PendingEnchantment
                });
                added++;
                continue;
            }

            var copy = new Planting(src.SourceId, src.TargetRarity, src.X, src.Count, src.SourceRarity, src.Upgraded, src.Title)
            {
                SourceUpgraded = src.SourceUpgraded,
                UpgradeLevel = src.UpgradeLevel,
                TargetedHarvestId = src.TargetedHarvestId,
                PendingEnchantment = src.PendingEnchantment,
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
            SourceUpgraded = target.IsUpgraded,
            UpgradeLevel = target.CurrentUpgradeLevel,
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

        var readyPairs = BuildReadyCultivatePairs(player);
        var cards = state.Hand.Cards
            .Concat(state.DrawPile.Cards)
            .Concat(state.DiscardPile.Cards)
            .Concat(readyPairs.Select(p => p.DisplayCard))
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
            var readyMatch = readyPairs.FirstOrDefault(p => ReferenceEquals(p.DisplayCard, card));
            if (readyMatch.Planting is not null)
            {
                if (await PlantReadyPlanting(ctx, player, readyMatch.Planting, extraTurns: 0, harvestImmediately: false, extraCopies: 0))
                    done++;
                continue;
            }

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

    /// <summary>
    /// 直接将停留在栽培区的待收获牌重新栽培：因为未离开栽培区，不触发收获（也不触发枯萎），
    /// 按正常栽培规则重新进入倒计时并触发栽培相关效果。
    /// </summary>
    private static async Task<bool> PlantReadyPlanting(
        PlayerChoiceContext ctx,
        Player player,
        Planting readyPlanting,
        int extraTurns = 0,
        bool harvestImmediately = false,
        int extraCopies = 0)
    {
        try
        {
            if (!CultivateFlags.CanCultivate(player))
            {
                Log.Info("[Cultivate] blocked by FusionNoCultivatePower");
                return false;
            }

            var power = player.Creature?.GetPower<FusionCultivateFieldPower>();
            if (power is null || !readyPlanting.IsReady || readyPlanting.ReadyCard is not { } target)
                return false;

            if (!power.Pending.Remove(readyPlanting))
                return false;

            // 永久栽培：不进收获倒计时，而是留在栽培区里
            if (target is CultivateCard { CultivatesPermanently: true } permanent)
            {
                var permPlanting = new Planting(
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
                    StoredBlock = permanent.PermanentBlockValue,
                    StoredDamage = permanent.PermanentDamageValue,
                    Card = target
                };
                power.Pending.Add(permPlanting);
                CultivatePileUI.Refresh(player);
                await NotifyCultivated(ctx, player);
                for (int i = 0; i < extraCopies; i++)
                    await CultivateCopy(ctx, player, target);
                Log.Info($"[Cultivate] permanently re-planted ready card {target.Id} (no harvest)");
                return true;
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
                SourceUpgraded = target.IsUpgraded,
                UpgradeLevel = target.CurrentUpgradeLevel,
                CultivatedOnTurn = player.PlayerCombatState?.TurnNumber,
                TargetedHarvestId = (target as CultivateCard)?.TargetedHarvestCardId
            };

            var fast = player.Creature?.GetPower<FusionNextCultivateFastPower>();
            if (fast is not null)
                planting.TurnsLeft = 1;

            power.Pending.Add(planting);
            if (fast is not null)
                await PowerCmd.Remove(fast);
            CultivatePileUI.Refresh(player);
            await NotifyCultivated(ctx, player);

            if (target is CultivateCard cultivatedCard)
                await cultivatedCard.OnCultivated(ctx, player);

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
                    SourceUpgraded = planting.SourceUpgraded,
                    UpgradeLevel = planting.UpgradeLevel,
                    CultivatedOnTurn = planting.CultivatedOnTurn,
                    TargetedHarvestId = planting.TargetedHarvestId
                };
                copy.TurnsLeft = planting.TurnsLeft;
                power.Pending.Add(copy);
                await NotifyCultivated(ctx, player);
                if (target is CultivateCard sourceCard)
                    await sourceCard.OnCultivated(ctx, player);
            }
            CultivatePileUI.Refresh(player);

            Log.Info($"[Cultivate] re-planted ready card {target.Id} (no harvest) X={x} count={planting.Count} copies={extraCopies}");
            if ((harvestImmediately || extraTurns != 0) && power.Pending.Contains(planting))
            {
                if (harvestImmediately)
                {
                    planting.TurnsLeft = 0;
                    await MatureReady(ctx, player, power, [planting]);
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
            Log.Error($"[Cultivate] re-plant ready card failed: {e}");
            return false;
        }
    }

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
                SourceUpgraded = target.IsUpgraded,
                UpgradeLevel = target.CurrentUpgradeLevel,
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
                    SourceUpgraded = planting.SourceUpgraded,
                    UpgradeLevel = planting.UpgradeLevel,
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
                    await MatureReady(ctx, player, power, [planting]);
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

    public static Task<int> MatureAll(PlayerChoiceContext ctx, Player player, FusionCultivateFieldPower power)
        => MatureReady(ctx, player, power, power.Pending);

    public static Task<int> HarvestAll(PlayerChoiceContext ctx, Player player, FusionCultivateFieldPower power)
        => MatureAll(ctx, player, power);

    private static async Task<int> MatureReady(
        PlayerChoiceContext ctx,
        Player player,
        FusionCultivateFieldPower power,
        IEnumerable<Planting> crops)
    {
        var harvestBonus = player.Creature?.GetPower<FusionFarmerFormPower>()?.Amount ?? 0;
        int maturedCrops = 0;

        foreach (var p in crops.Where(p => !p.Permanent && !p.IsReady && p.TurnsLeft <= 0).ToList())
        {
            int index = power.Pending.IndexOf(p);
            if (index < 0)
                continue;

            int yield = Math.Max(1, p.Count + harvestBonus);
            var generated = new List<CardModel>(yield);
            for (int i = 0; i < yield; i++)
            {
                try
                {
                    if (CreateReadyCard(player, p) is { } card)
                        generated.Add(card);
                }
                catch (Exception e)
                {
                    Log.Error($"[Cultivate] mature failed: {e}");
                }
            }

            if (generated.Count == 0)
                continue;

            power.Pending.RemoveAt(index);
            for (int i = 0; i < generated.Count; i++)
            {
                var card = generated[i];
                var readyPlanting = new Planting(
                    p.SourceId,
                    p.TargetRarity,
                    p.X,
                    1,
                    p.SourceRarity,
                    card.IsUpgraded,
                    PlantingTitle(card))
                {
                    SourceUpgraded = p.SourceUpgraded,
                    IsReady = true,
                    TurnsLeft = 0,
                    ReadyCard = card,
                    CultivatedOnTurn = p.CultivatedOnTurn,
                    TargetedHarvestId = p.TargetedHarvestId,
                    PendingEnchantment = p.PendingEnchantment
                };
                power.Pending.Insert(Math.Min(index + i, power.Pending.Count), readyPlanting);
                Log.Info($"[Cultivate] ready to harvest: {card.Id} (X={p.X}, upgraded={card.IsUpgraded})");
            }

            maturedCrops++;
        }

        CultivatePileUI.Refresh(player);
        await Task.CompletedTask;
        return maturedCrops;
    }

    private static CardModel? CreateReadyCard(Player player, Planting p)
    {
        var canonical = p.TargetedHarvestId is { } targetedId
            ? ModelDb.GetByIdOrNull<CardModel>(targetedId)
            : p.SourceRarity == CardRarity.Ancient
                ? ModelDb.GetByIdOrNull<CardModel>(p.SourceId)
                : Pick(player, p.TargetRarity, p.X, p.SourceRarity == CardRarity.Curse);

        if (canonical is null)
        {
            Log.Warn($"[Cultivate] empty pool: target={p.TargetRarity} X={p.X}");
            return null;
        }

        var combat = player.Creature.CombatState;
        if (combat is null)
        {
            Log.Warn("[Cultivate] no combat state");
            return null;
        }

        var card = combat.CreateCard(canonical, player);
        if (card is null)
            return null;

        // 升级继承：被栽培的牌是升级版，产物牌也是升级版
        if (p.Upgraded && !card.IsUpgraded && card.IsUpgradable)
        {
            try
            {
                CardCmd.Upgrade(card, MegaCrit.Sts2.Core.Nodes.CommonUi.CardPreviewStyle.None);
                Log.Info($"[Cultivate] inherited upgrade -> {card.Id} upgraded={card.IsUpgraded}");
            }
            catch (Exception e)
            {
                Log.Warn($"[Cultivate] upgrade inherit failed: {e.GetType().Name}");
            }
        }

        if (!card.EnergyCost.CostsX)
            card.EnergyCost.SetUntilPlayed(1, reduceOnly: true);

        if (p.PendingEnchantment is { } pendingEnchantment)
        {
            try
            {
                ApplyCombatEnchantment(card, pendingEnchantment);
                Log.Info($"[Cultivate] applied pending enchantment {pendingEnchantment.EnchantmentId} -> {card.Id}");
            }
            catch (Exception e)
            {
                Log.Warn($"[Cultivate] apply pending enchantment failed: {e.Message}");
            }
        }

        if (player.Creature?.GetPower<FusionEpigeneticsPower>() is not null && !card.EnergyCost.CostsX)
            card.EnergyCost.SetUntilPlayed(0, reduceOnly: true);

        RegisterReadyCardForCombat(player, card);
        return card;
    }

    private static readonly System.Reflection.MethodInfo? IdCardIfNecessaryMethod =
        AccessTools.Method(typeof(NetCombatCardDb), "IdCardIfNecessary", [typeof(CardModel)]);

    internal static void RegisterReadyCardForCombat(Player player, CardModel card)
    {
        if (player.Creature?.CombatState is CombatState combat && !combat.ContainsCard(card))
            combat.AddCard(card, player);

        IdCardIfNecessaryMethod?.Invoke(NetCombatCardDb.Instance, [card]);
    }

    public static bool IsReadyCard(CardModel? card)
    {
        if (card is null || !card.IsMutable)
            return false;
        if (card.Owner?.Creature?.GetPower<FusionCultivateFieldPower>() is not { } field)
            return false;
        return field.Pending.Any(p => p.IsReady && ReferenceEquals(p.ReadyCard, card));
    }

    public static bool TryFindReadyPlanting(Player? player, CardModel? card, out Planting planting)
    {
        planting = null!;
        if (card is null || !card.IsMutable || player?.Creature?.GetPower<FusionCultivateFieldPower>() is not { } field)
            return false;

        foreach (var p in field.Pending)
        {
            if (p.IsReady && ReferenceEquals(p.ReadyCard, card))
            {
                planting = p;
                return true;
            }
        }
        return false;
    }

    /// <summary>直接将一张卡牌加入目标玩家的待收获区（可用于绿友会为非小松绿队友临时启用待收获区）。</summary>
    public static async Task AddReadyCardToPlayer(PlayerChoiceContext ctx, Player targetPlayer, CardModel card)
    {
        var power = await GetOrApply(ctx, targetPlayer, card);
        if (power is null)
            return;

        RegisterReadyCardForCombat(targetPlayer, card);
        if (targetPlayer.Creature?.GetPower<FusionEpigeneticsPower>() is not null && !card.EnergyCost.CostsX)
            card.EnergyCost.SetUntilPlayed(0, reduceOnly: true);
        power.Pending.Add(new Planting(
            card.Id,
            TargetRarity(card.Rarity),
            XOf(card),
            1,
            card.Rarity,
            card.IsUpgraded,
            PlantingTitle(card))
        {
            SourceUpgraded = card.IsUpgraded,
            IsReady = true,
            TurnsLeft = 0,
            ReadyCard = card,
            CultivatedOnTurn = targetPlayer.PlayerCombatState?.TurnNumber
        });
        CultivatePileUI.Refresh(targetPlayer);
    }

    /// <summary>回合结束时，所有未打出的待收获牌自动收获并进入弃牌堆。</summary>
    public static async Task AutoHarvestReadyToDiscard(
        PlayerChoiceContext ctx,
        Player player,
        FusionCultivateFieldPower power)
    {
        var readyList = power.Pending.Where(p => p.IsReady && p.ReadyCard is not null).ToList();
        foreach (var p in readyList)
        {
            if (!power.Pending.Remove(p))
                continue;

            var card = p.ReadyCard!;
            try
            {
                var result = player.Creature?.CombatState?.ContainsCard(card) == true
                    ? await CardPileCmd.Add(card, PileType.Discard)
                    : await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Discard, player);
                if (!result.success && card.Pile is null)
                {
                    Log.Warn($"[Cultivate] auto-harvest discard rejected: {card.Id}");
                    continue;
                }
            }
            catch (Exception e)
            {
                Log.Error($"[Cultivate] auto-harvest discard failed: {e}");
                if (card.Pile is null)
                    continue;
            }

            Log.Info($"[Cultivate] auto-harvested to discard: {card.Id}");
            await CompleteHarvestEffects(ctx, player, card, p);
        }

        CultivatePileUI.Refresh(player);
    }

    /// <summary>手动打出待收获牌时完成收获状态变更与后续触发。</summary>
    public static async Task CompleteHarvestFromPlay(
        PlayerChoiceContext ctx,
        Player player,
        Planting planting,
        CardModel card)
    {
        player.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending.Remove(planting);
        await CompleteHarvestEffects(ctx, player, card, planting);
        CultivatePileUI.Refresh(player);
    }

    /// <summary>执行一次收获的附带效果与钩子通知（世界树、腐殖循环、丰饶、初收护符、得意的农村入等）。</summary>
    public static async Task CompleteHarvestEffects(
        PlayerChoiceContext ctx,
        Player player,
        CardModel card,
        Planting p)
    {
        var combat = player.Creature?.CombatState;
        if (combat is not null)
        {
            // 世界树：额外获得 1 张同稀有度的牌
            if (player.Creature?.GetPower<FusionWorldTreePower>() is not null)
            {
                bool statusExtra = card.Rarity == CardRarity.Status;
                var extra = Pick(player, card.Rarity, p.X, statusExtra) ?? Pick(player, card.Rarity, p.X, statusExtra);
                if (extra is not null && combat.CreateCard(extra, player) is { } extraCard)
                {
                    var hand = player.PlayerCombatState?.Hand;
                    var dest = hand is not null && hand.Cards.Count < CardPile.MaxCardsInHand ? PileType.Hand : PileType.Discard;
                    await CardPileCmd.AddGeneratedCardToCombat(extraCard, dest, player);
                    Log.Info($"[Cultivate] world tree extra -> {extraCard.Id} ({dest})");
                }
            }

            // 腐殖循环：收获的牌复制一张加入手牌
            if (player.Creature?.GetPower<FusionHumusCyclePower>() is not null)
            {
                var canonical = ModelDb.GetByIdOrNull<CardModel>(card.Id);
                if (canonical is not null && combat.CreateCard(canonical, player) is { } copyCard)
                {
                    var hand = player.PlayerCombatState?.Hand;
                    var dest = hand is not null && hand.Cards.Count < CardPile.MaxCardsInHand ? PileType.Hand : PileType.Discard;
                    await CardPileCmd.AddGeneratedCardToCombat(copyCard, dest, player);
                    Log.Info($"[Cultivate] humus cycle copy -> {copyCard.Id} ({dest})");
                }
            }
        }

        await NotifyHarvested(ctx, player, card);
    }

    /// <summary>NetPlayCardAction 将 targetId 序列化为 6 位无符号整数（0..63），用 63 作为“收获至手牌”哨兵值。</summary>
    internal const uint HarvestToHandTargetId = 63u;

    /// <summary>尝试将一张待收获牌通过游戏原生 PlayCardAction 同步入队并手动打出。</summary>
    public static bool TryEnqueueReadyCardPlay(
        Player player,
        Planting planting,
        MegaCrit.Sts2.Core.Entities.Creatures.Creature? target)
    {
        if (!planting.IsReady || planting.ReadyCard is not { } card || IsHarvestBlocked(player))
            return false;

        if (!card.CanPlayTargeting(target))
            return false;

        var field = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (field is null || !field.Pending.Contains(planting))
            return false;

        RegisterReadyCardForCombat(player, card);
        return card.TryManualPlay(target);
    }

    /// <summary>将一张待收获牌通过 PlayCardAction（哨兵 TargetId=63）同步入队并收获至手牌。</summary>
    public static bool TryEnqueueReadyCardHarvestToHand(Player player, Planting planting)
    {
        if (!planting.IsReady || planting.ReadyCard is not { } card || IsHarvestBlocked(player))
            return false;

        var field = player.Creature?.GetPower<FusionCultivateFieldPower>();
        if (field is null || !field.Pending.Contains(planting))
            return false;

        var hand = player.PlayerCombatState?.Hand;
        if (hand is null || hand.Cards.Count >= CardPile.MaxCardsInHand)
            return false;

        RegisterReadyCardForCombat(player, card);
        var netCard = MegaCrit.Sts2.Core.Entities.Multiplayer.NetCombatCard.FromModel(card);
        var action = new MegaCrit.Sts2.Core.GameActions.PlayCardAction(player, netCard, card.Id, HarvestToHandTargetId);
        MegaCrit.Sts2.Core.Runs.RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(action);
        return true;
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
    /// <summary>亲本在被栽培时是否处于升级状态（回交种引用亲本时使用）。</summary>
    public bool SourceUpgraded { get; init; }
    /// <summary>被栽培牌的升级等级（支持多级升级，如微小种子 +2）。</summary>
    public int UpgradeLevel { get; init; }
    public string Title { get; }
    public int TurnsLeft { get; set; }

    /// <summary>待收获：倒计时已归零并生成产物牌，于栽培区等待打出或回合末收获。</summary>
    public bool IsReady { get; set; }

    /// <summary>待收获时已生成的产物卡牌实例。</summary>
    public CardModel? ReadyCard { get; set; }

    /// <summary>被栽培时的玩家回合号；直接复制的作物没有栽培动作。</summary>
    public int? CultivatedOnTurn { get; init; }

    /// <summary>定向收获：若非 null，则成熟时固定收获该目标牌。</summary>
    public ModelId? TargetedHarvestId { get; init; }

    /// <summary>等待施加于栽培产物的战斗内附魔规格（覆盖式）。</summary>
    public PendingEnchantmentSpec? PendingEnchantment { get; set; }

    /// <summary>永久栽培：不参与倒计时和收获。</summary>
    public bool Permanent { get; set; }

    /// <summary>永久栽培当前使用的格挡值，每次触发后翻倍。</summary>
    public decimal StoredBlock { get; set; }

    /// <summary>永久栽培当前使用的伤害值，每次触发后翻倍。</summary>
    public decimal StoredDamage { get; set; }

    /// <summary>永久栽培对应的卡牌实例，用于伤害来源与卡面信息。</summary>
    public CardModel? Card { get; set; }
}
