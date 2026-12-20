using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Viridis.Cards;
using Viridis.Characters;
using Viridis.Powers;

namespace Viridis.Hype;

public enum PolarityStance
{
    Hater,
    Lurking,
    Kaozi
}

/// <summary>同接与双极姿态体系的共用入口：计数读写、互抵与上限控制、战斗初始化。</summary>
public static class HypeSystem
{
    public const int MaxPolarityStacks = 7;
    public const int StanceThreshold = 3;
    public const int AntiStompVigorPerStack = 1;
    public const int HaterStanceHitViewerPerStack = 1;

    private static bool _mutatingPolarity;
    private static readonly Dictionary<Player, int> _kaoziStanceTriggeredTurn = new();
    private static readonly Dictionary<Player, int> _kaoziTurnStartViewerTurn = new();
    private static readonly Dictionary<Player, int> _antiStompTurnStartVigorTurn = new();

    internal static bool IsMutatingPolarity => _mutatingPolarity;

    internal static void ResetTurnTriggers()
    {
        _kaoziStanceTriggeredTurn.Clear();
        _kaoziTurnStartViewerTurn.Clear();
        _antiStompTurnStartVigorTurn.Clear();
    }

    internal static bool TryClaimKaoziTurnStartViewer(Player player)
    {
        int turn = player.PlayerCombatState?.TurnNumber ?? -1;
        if (_kaoziTurnStartViewerTurn.TryGetValue(player, out int prev) && prev == turn)
            return false;
        _kaoziTurnStartViewerTurn[player] = turn;
        return true;
    }

    internal static bool TryClaimAntiStompTurnStartVigor(Player player)
    {
        int turn = player.PlayerCombatState?.TurnNumber ?? -1;
        if (_antiStompTurnStartVigorTurn.TryGetValue(player, out int prev) && prev == turn)
            return false;
        _antiStompTurnStartVigorTurn[player] = turn;
        return true;
    }

    internal static bool TryClaimKaoziStanceTrigger(Player player)
    {
        int turn = player.PlayerCombatState?.TurnNumber ?? -1;
        if (_kaoziStanceTriggeredTurn.TryGetValue(player, out int prev) && prev == turn)
            return false;
        _kaoziStanceTriggeredTurn[player] = turn;
        return true;
    }

    public static bool IsHaterHitDamage(DamageResult result, ValueProp props)
        => !props.HasFlag(ValueProp.Unblockable)
            && (result.TotalDamage > 0 || result.BlockedDamage > 0 || result.UnblockedDamage > 0);

    public static int GetAmount(Player? player)
        => player?.Creature?.GetPower<HypeCounterPower>()?.Amount ?? 0;

    public static int KaoziStacks(Player? player)
        => player?.Creature?.GetPower<KaoziPower>()?.Amount ?? 0;

    public static int AntiStompStacks(Player? player)
        => player?.Creature?.GetPower<AntiStompPower>()?.Amount ?? 0;

    public static int NetPolarity(Player? player)
        => Math.Clamp(KaoziStacks(player) - AntiStompStacks(player), -MaxPolarityStacks, MaxPolarityStacks);

    public static PolarityStance GetStance(Player? player)
    {
        int net = NetPolarity(player);
        if (net > StanceThreshold)
            return PolarityStance.Kaozi;
        if (net < -StanceThreshold)
            return PolarityStance.Hater;
        return PolarityStance.Lurking;
    }

    public static bool HasCalathea(Player? player)
        => player?.Creature?.GetPower<LooksLikeCalatheaPower>() is not null;

    public static bool IsInLurkingStance(Player? player)
        => GetStance(player) == PolarityStance.Lurking;

    public static bool IsInKaoziStance(Player? player)
        => GetStance(player) == PolarityStance.Kaozi
            || (IsInLurkingStance(player) && HasCalathea(player));

    public static bool IsInHaterStance(Player? player)
        => GetStance(player) == PolarityStance.Hater
            || (IsInLurkingStance(player) && HasCalathea(player));

    /// <summary>有效考子等级：持有「看着像某种竹芋」且处于黑听姿态时至少视为 lv4。</summary>
    public static int EffectiveKaoziLevel(Player? player)
    {
        int actual = KaoziStacks(player);
        return IsInLurkingStance(player) && HasCalathea(player) ? Math.Max(4, actual) : actual;
    }

    /// <summary>有效反踩等级：持有「看着像某种竹芋」且处于黑听姿态时至少视为 lv4。</summary>
    public static int EffectiveAntiStompLevel(Player? player)
    {
        int actual = AntiStompStacks(player);
        return IsInLurkingStance(player) && HasCalathea(player) ? Math.Max(4, actual) : actual;
    }

    /// <summary>
    /// 小松绿始终显示；其它角色只有在任意战斗牌堆里出现同接相关卡时才显示。
    /// </summary>
    public static bool ShouldShow(Player? player)
    {
        if (player is null)
            return false;

        if (player.Character is ViridisCharacter)
            return true;

        var combatState = player.PlayerCombatState;
        return combatState is not null && combatState.AllCards.Any(IsHypeRelated);
    }

    public static bool IsHypeRelated(CardModel card)
        => card is IHypeCard || card.Keywords.Contains(ViewerCountKeyword.Value);

    /// <summary>确保该玩家有隐藏的同接计数器；重复调用无副作用。</summary>
    public static void Ensure(Player? player)
    {
        if (player?.Creature is null)
            return;

        if (player.Creature.GetPower<HypeCounterPower>() is not null)
            return;

        TaskHelper.RunSafely(ApplyAsync(player));
    }

    private static async Task ApplyAsync(Player player)
    {
        var power = await PowerCmd.Apply<HypeCounterPower>(
            new BlockingPlayerChoiceContext(),
            player.Creature,
            1m,
            player.Creature,
            null,
            silent: true);

        power?.SetAmount(0);
        HypeCounterUI.Refresh(player);
        PolarityBarUI.Refresh(player);
    }

    public static void Add(Player? player, int amount)
    {
        if (player is null || amount <= 0)
            return;

        // 红sc 在手牌中时，无法获得同接
        if (player.PlayerCombatState?.Hand.Cards.Any(c => c is RedSuperChat) == true)
            return;

        var power = player.Creature?.GetPower<HypeCounterPower>();
        if (power is null)
            return;

        power.SetAmount(power.Amount + amount);
        HypeCounterUI.Refresh(player);

        var coinStream = player.Creature?.GetPower<CoinStreamPower>();
        if (coinStream is not null)
            TaskHelper.RunSafely(coinStream.OnHypeGained(amount));
    }

    /// <summary>消耗并返回当前全部同接计数。</summary>
    public static int ConsumeViewer(Player? player)
    {
        var power = player?.Creature?.GetPower<HypeCounterPower>();
        if (power is null || power.Amount <= 0)
            return 0;

        int amount = power.Amount;
        power.SetAmount(0);
        HypeCounterUI.Refresh(player);
        return amount;
    }

    /// <summary>失去所有考子和反踩，返回累计失去的层数。</summary>
    public static async Task<int> ClearPolarity(PlayerChoiceContext ctx, Player? player)
    {
        if (player?.Creature is not { } creature)
            return 0;

        var beforeStance = GetStance(player);
        int removed = 0;

        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            if (creature.GetPower<KaoziPower>() is { } kaozi)
            {
                removed += Math.Max(0, kaozi.Amount);
                await PowerCmd.Remove(kaozi);
            }
            if (creature.GetPower<AntiStompPower>() is { } anti)
            {
                removed += Math.Max(0, anti.Amount);
                await PowerCmd.Remove(anti);
            }
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        if (outer)
            await NotifyIfStanceChanged(ctx, player, beforeStance);

        return removed;
    }

    /// <summary>刷新依赖考子/反踩层数的 UI 与动态耗能卡（如红色钢镚）。</summary>
    public static void RefreshPolarityDependents(Player? player)
    {
        if (player is null)
            return;

        PolarityBarUI.Refresh(player);

        var hand = player.PlayerCombatState?.Hand;
        if (hand is null)
            return;

        foreach (var card in hand.Cards)
        {
            if (card is RedCoin)
                card.InvokeEnergyCostChanged();
        }
    }

    internal static async Task NotifyIfStanceChanged(PlayerChoiceContext ctx, Player? player, PolarityStance beforeStance)
    {
        if (player?.Creature is null)
            return;

        var afterStance = GetStance(player);
        if (beforeStance == afterStance)
            return;

        var smug = player.Creature.GetPower<SmugVillagerPower>();
        if (smug is not null)
            await smug.OnStanceChanged(ctx, player);
    }

    /// <summary>获得考子：先抵消反踩，剩余部分计入考子（上限 7）。</summary>
    public static async Task GainKaozi(
        PlayerChoiceContext ctx,
        Player? player,
        int amount,
        CardModel? cardSource = null)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        var beforeStance = GetStance(player);
        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            var anti = creature.GetPower<AntiStompPower>();
            if (anti is { Amount: > 0 })
            {
                int cancel = Math.Min(anti.Amount, amount);
                amount -= cancel;
                if (anti.Amount - cancel <= 0)
                    await PowerCmd.Remove(anti);
                else
                    anti.SetAmount(anti.Amount - cancel);
            }

            if (amount > 0)
            {
                var kaozi = creature.GetPower<KaoziPower>();
                int current = kaozi?.Amount ?? 0;
                int target = Math.Min(MaxPolarityStacks, current + amount);
                int delta = target - current;
                if (delta > 0)
                {
                    await PowerCmd.Apply<KaoziPower>(ctx, creature, delta, creature, cardSource, silent: true);
                    var updated = creature.GetPower<KaoziPower>();
                    if (updated is not null && updated.Amount > MaxPolarityStacks)
                        updated.SetAmount(MaxPolarityStacks);
                }
            }
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        if (outer)
            await NotifyIfStanceChanged(ctx, player, beforeStance);
    }

    /// <summary>获得反踩：若拥有本质调情则转为获得考子；否则先抵消考子，剩余计入反踩（上限 7）。</summary>
    public static async Task GainAntiStomp(
        PlayerChoiceContext ctx,
        Player? player,
        int amount,
        CardModel? cardSource = null)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        if (creature.GetPower<EssentialFlirtingPower>() is not null)
        {
            await GainKaozi(ctx, player, amount, cardSource);
            Add(player, amount);
            return;
        }

        var beforeStance = GetStance(player);
        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            var kaozi = creature.GetPower<KaoziPower>();
            if (kaozi is { Amount: > 0 })
            {
                int cancel = Math.Min(kaozi.Amount, amount);
                amount -= cancel;
                if (kaozi.Amount - cancel <= 0)
                    await PowerCmd.Remove(kaozi);
                else
                    kaozi.SetAmount(kaozi.Amount - cancel);
            }

            if (amount > 0)
            {
                var anti = creature.GetPower<AntiStompPower>();
                int current = anti?.Amount ?? 0;
                int target = Math.Min(MaxPolarityStacks, current + amount);
                int delta = target - current;
                if (delta > 0)
                {
                    await PowerCmd.Apply<AntiStompPower>(ctx, creature, delta, creature, cardSource, silent: true);
                    var updated = creature.GetPower<AntiStompPower>();
                    if (updated is not null && updated.Amount > MaxPolarityStacks)
                        updated.SetAmount(MaxPolarityStacks);
                }
            }
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        if (outer)
            await NotifyIfStanceChanged(ctx, player, beforeStance);
    }

    /// <summary>失去指定层数考子（不会转为反踩）。</summary>
    public static async Task LoseKaozi(PlayerChoiceContext ctx, Player? player, int amount)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        var kaozi = creature.GetPower<KaoziPower>();
        if (kaozi is null || kaozi.Amount <= 0)
            return;

        var beforeStance = GetStance(player);
        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            if (kaozi.Amount <= amount)
                await PowerCmd.Remove(kaozi);
            else
                kaozi.SetAmount(kaozi.Amount - amount);
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        if (outer)
            await NotifyIfStanceChanged(ctx, player, beforeStance);
    }

    /// <summary>失去指定层数反踩（不会转为考子）。</summary>
    public static async Task LoseAntiStomp(PlayerChoiceContext ctx, Player? player, int amount)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        var anti = creature.GetPower<AntiStompPower>();
        if (anti is null || anti.Amount <= 0)
            return;

        var beforeStance = GetStance(player);
        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            if (anti.Amount <= amount)
                await PowerCmd.Remove(anti);
            else
                anti.SetAmount(anti.Amount - amount);
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        if (outer)
            await NotifyIfStanceChanged(ctx, player, beforeStance);
    }

    /// <summary>兜底归一化：防止绕过入口直接 Apply 导致双极并存或超过上限 7。</summary>
    internal static async Task NormalizePolarity(PlayerChoiceContext ctx, Player? player)
    {
        if (_mutatingPolarity || player?.Creature is not { } creature)
            return;

        _mutatingPolarity = true;
        try
        {
            var kaozi = creature.GetPower<KaoziPower>();
            var anti = creature.GetPower<AntiStompPower>();

            if (kaozi is not null && kaozi.Amount <= 0)
            {
                await PowerCmd.Remove(kaozi);
                kaozi = null;
            }
            if (anti is not null && anti.Amount <= 0)
            {
                await PowerCmd.Remove(anti);
                anti = null;
            }

            if (kaozi is { Amount: > 0 } && anti is { Amount: > 0 })
            {
                int cancel = Math.Min(kaozi.Amount, anti.Amount);
                int remKaozi = kaozi.Amount - cancel;
                int remAnti = anti.Amount - cancel;

                if (remKaozi <= 0)
                    await PowerCmd.Remove(kaozi);
                else
                    kaozi.SetAmount(remKaozi);

                if (remAnti <= 0)
                    await PowerCmd.Remove(anti);
                else
                    anti.SetAmount(remAnti);
            }

            kaozi = creature.GetPower<KaoziPower>();
            if (kaozi is not null && kaozi.Amount > MaxPolarityStacks)
                kaozi.SetAmount(MaxPolarityStacks);

            anti = creature.GetPower<AntiStompPower>();
            if (anti is not null && anti.Amount > MaxPolarityStacks)
                anti.SetAmount(MaxPolarityStacks);
        }
        finally
        {
            _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }
    }
}
