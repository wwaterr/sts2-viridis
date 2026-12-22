using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using Viridis.Cards;
using Viridis.Characters;
using Viridis.Cultivate;
using Viridis.Powers;

namespace Viridis.Hype;

/// <summary>同接（0.5 精度）、考子与反踩（10→6 溢流）。两种层数互相抵消，量值由游戏原生能力系统保存。</summary>
public static class HypeSystem
{
    public const int OverflowThreshold = 10;
    public const int OverflowCost = 4;
    public const int ReboundPoint = 6;
    public const int AntiStompOverflowVigor = 8;

    private static bool _mutatingPolarity;
    private static readonly Dictionary<Player, int> _kaoziTurnStartViewerTurn = new();

    internal static bool IsMutatingPolarity => _mutatingPolarity;

    internal static void ResetTurnTriggers()
    {
        _kaoziTurnStartViewerTurn.Clear();
    }

    internal static bool TryClaimKaoziTurnStartViewer(Player player)
    {
        int turn = player.PlayerCombatState?.TurnNumber ?? -1;
        if (_kaoziTurnStartViewerTurn.TryGetValue(player, out int prev) && prev == turn)
            return false;
        _kaoziTurnStartViewerTurn[player] = turn;
        return true;
    }

    public static int GetHalfAmount(Player? player)
        => player?.Creature?.GetPower<FusionHypeCounterPower>()?.HalfAmount ?? 0;

    /// <summary>返回向下取整后的整数同接。</summary>
    public static int GetAmount(Player? player)
        => GetHalfAmount(player) / 2;

    public static string FormatHalf(int half)
        => (half & 1) == 0 ? (half / 2).ToString() : $"{half / 2}.5";

    /// <summary>返回向下取整后的同接显示文本（内部存储仍保留 0.5 精度用于累计）。</summary>
    public static string FormatAmount(Player? player)
        => GetAmount(player).ToString();

    public static int KaoziStacks(Player? player)
        => player?.Creature?.GetPower<FusionKaoziPower>()?.Amount ?? 0;

    public static int AntiStompStacks(Player? player)
        => player?.Creature?.GetPower<FusionAntiStompPower>()?.Amount ?? 0;

    /// <summary>滑条净值（[-10, +10]）：正为考子，负为反踩。</summary>
    public static int NetPolarity(Player? player)
        => Math.Clamp(KaoziStacks(player) - AntiStompStacks(player), -OverflowThreshold, OverflowThreshold);

    internal static string LeafMood(Player? player)
        => KaoziStacks(player) > 0 ? "happy" : AntiStompStacks(player) > 0 ? "angry" : "calm";

    private static bool IsPlayerTurn(Player player)
        => player.Creature?.CombatState?.CurrentSide == CombatSide.Player;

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

        if (player.Creature.GetPower<FusionHypeCounterPower>() is not null)
            return;

        TaskHelper.RunSafely(ApplyAsync(player));
    }

    private static async Task ApplyAsync(Player player)
    {
        var power = await PowerCmd.Apply<FusionHypeCounterPower>(
            new BlockingPlayerChoiceContext(),
            player.Creature,
            1m,
            player.Creature,
            null,
            silent: true);

        power?.SetHalfAmount(0);
        HypeCounterUI.Refresh(player);
        PolarityBarUI.Refresh(player);
    }

    public static void Add(Player? player, int amount)
    {
        if (amount <= 0)
            return;

        AddHalf(player, (int)Math.Min(int.MaxValue, (long)amount * 2));
    }

    /// <summary>按 0.5 单位累加同接（halfAmount = 1 代表增加 0.5 同接）。</summary>
    public static void AddHalf(Player? player, int halfAmount)
    {
        if (player is null || halfAmount <= 0)
            return;

        // 红sc 在手牌中时，无法获得同接
        if (player.PlayerCombatState?.Hand.Cards.Any(c => c is RedSuperChat) == true)
            return;

        var power = player.Creature?.GetPower<FusionHypeCounterPower>();
        if (power is null)
            return;

        int beforeHalf = power.HalfAmount;
        int nextHalf = (int)Math.Min(int.MaxValue, (long)beforeHalf + halfAmount);
        power.SetHalfAmount(nextHalf);
        if (power.HalfAmount == beforeHalf)
            return;

        HypeCounterUI.Refresh(player);

        int gainedWhole = (power.HalfAmount / 2) - (beforeHalf / 2);
        if (gainedWhole > 0 && player.Creature?.GetPower<FusionCoinStreamPower>() is { } coinStream)
            TaskHelper.RunSafely(coinStream.OnHypeGained(gainedWhole));
    }

    /// <summary>消耗全部同接（含 0.5 尾数），并返回整数部分。</summary>
    public static int ConsumeViewer(Player? player)
    {
        var power = player?.Creature?.GetPower<FusionHypeCounterPower>();
        if (power is null || power.HalfAmount <= 0)
            return 0;

        int amount = power.HalfAmount / 2;
        power.SetHalfAmount(0);
        HypeCounterUI.Refresh(player);
        return amount;
    }

    /// <summary>失去所有考子和反踩，返回累计失去的层数。</summary>
    public static async Task<int> ClearPolarity(PlayerChoiceContext ctx, Player? player)
    {
        if (player?.Creature is not { } creature)
            return 0;

        int removed = 0;

        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            if (creature.GetPower<FusionKaoziPower>() is { } kaozi)
            {
                removed += Math.Max(0, kaozi.Amount);
                await PowerCmd.Remove(kaozi);
            }
            if (creature.GetPower<FusionAntiStompPower>() is { } anti)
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

        return removed;
    }

    /// <summary>反转考子/反踩极性：清除现有层数后互换获得。</summary>
    public static async Task InvertPolarity(
        PlayerChoiceContext ctx,
        Player? player,
        CardModel? cardSource = null)
    {
        if (player?.Creature is null)
            return;

        int kaozi = KaoziStacks(player);
        int anti = AntiStompStacks(player);
        if (kaozi == 0 && anti == 0)
            return;

        await ClearPolarity(ctx, player);

        if (kaozi > 0)
            await GainAntiStomp(ctx, player, kaozi, cardSource);
        if (anti > 0)
            await GainKaozi(ctx, player, anti, cardSource);
    }

    /// <summary>刷新依赖考子/反踩层数的 UI。</summary>
    public static void RefreshPolarityDependents(Player? player)
    {
        if (player is null)
            return;

        PolarityBarUI.Refresh(player);
        LeafCompanion.Refresh(player);
    }

    private static int ConsumeOverflow(PowerModel power)
    {
        int triggers = 0;
        int rem = power.Amount;
        while (rem >= OverflowThreshold)
        {
            rem -= OverflowCost;
            triggers++;
        }

        if (triggers > 0)
            power.SetAmount(rem);

        return triggers;
    }

    /// <summary>检定并结算考子 >= 10 的溢流（每触发 1 次失去 4 层并提供 1 次可选手牌栽培）。</summary>
    internal static async Task ResolveKaoziOverflow(
        PlayerChoiceContext ctx,
        Player? player,
        AbstractModel? source = null,
        bool forceResolveEvenOffTurn = false)
    {
        if (player?.Creature is not { } creature)
            return;

        if (!forceResolveEvenOffTurn && !IsPlayerTurn(player))
            return;

        int triggers = 0;
        AbstractModel? fallbackSource = source;
        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            var kaozi = creature.GetPower<FusionKaoziPower>();
            if (kaozi is { Amount: >= OverflowThreshold })
            {
                fallbackSource ??= kaozi;
                triggers = ConsumeOverflow(kaozi);
                if (triggers > 0)
                    PolarityBarUI.NotifyOverflow(player, isKaozi: true);
            }
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            if (triggers > 0)
                RefreshPolarityDependents(player);
        }

        if (triggers > 0)
            await CultivateSystem.EnqueueOptionalHandCultivate(ctx, player, triggers, fallbackSource);
    }

    /// <summary>检定并结算反踩 >= 10 的溢流（每触发 1 次失去 4 层并获得 8 点活力）。</summary>
    internal static async Task ResolveAntiStompOverflow(
        PlayerChoiceContext ctx,
        Player? player,
        CardModel? cardSource = null)
        => await ResolveAntiStompOverflow(ctx, player, (AbstractModel?)cardSource);

    internal static async Task ResolveAntiStompOverflow(
        PlayerChoiceContext ctx,
        Player? player,
        AbstractModel? source)
    {
        if (player?.Creature is not { } creature)
            return;

        int triggers = 0;
        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            var anti = creature.GetPower<FusionAntiStompPower>();
            if (IsPlayerTurn(player) && anti is { Amount: >= OverflowThreshold })
            {
                triggers = ConsumeOverflow(anti);
                if (triggers > 0)
                    PolarityBarUI.NotifyOverflow(player, isKaozi: false);
            }
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            if (triggers > 0)
                RefreshPolarityDependents(player);
        }

        if (triggers > 0)
        {
            await PowerCmd.Apply<VigorPower>(
                ctx,
                creature,
                triggers * (decimal)AntiStompOverflowVigor,
                creature,
                source as CardModel);
        }
    }

    /// <summary>获得考子：先抵消反踩，剩余部分计入考子；己方回合内达到 10 时循环溢流回撤。</summary>
    public static async Task GainKaozi(
        PlayerChoiceContext ctx,
        Player? player,
        int amount,
        CardModel? cardSource = null)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        int overflowTriggers = 0;
        AbstractModel? overflowSource = cardSource;
        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            var anti = creature.GetPower<FusionAntiStompPower>();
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
                await PowerCmd.Apply<FusionKaoziPower>(ctx, creature, amount, creature, cardSource);

            if (outer && IsPlayerTurn(player) && creature.GetPower<FusionKaoziPower>() is { Amount: >= OverflowThreshold } kaozi)
            {
                overflowSource ??= kaozi;
                overflowTriggers = ConsumeOverflow(kaozi);
                if (overflowTriggers > 0)
                    PolarityBarUI.NotifyOverflow(player, isKaozi: true);
            }
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        if (overflowTriggers > 0)
            await CultivateSystem.EnqueueOptionalHandCultivate(ctx, player, overflowTriggers, overflowSource);
    }

    /// <summary>获得反踩：若拥有本质调情则转为获得考子；否则先抵消考子，剩余计入反踩；达到 10 时循环溢流得活力。</summary>
    public static async Task GainAntiStomp(
        PlayerChoiceContext ctx,
        Player? player,
        int amount,
        CardModel? cardSource = null)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        if (creature.GetPower<FusionEssentialFlirtingPower>() is not null)
        {
            await GainKaozi(ctx, player, amount, cardSource);
            return;
        }

        int overflowTriggers = 0;
        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            var kaozi = creature.GetPower<FusionKaoziPower>();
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
                await PowerCmd.Apply<FusionAntiStompPower>(ctx, creature, amount, creature, cardSource);

            if (outer && IsPlayerTurn(player) && creature.GetPower<FusionAntiStompPower>() is { Amount: >= OverflowThreshold } anti)
            {
                overflowTriggers = ConsumeOverflow(anti);
                if (overflowTriggers > 0)
                    PolarityBarUI.NotifyOverflow(player, isKaozi: false);
            }
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        if (overflowTriggers > 0)
        {
            await PowerCmd.Apply<VigorPower>(
                ctx,
                creature,
                overflowTriggers * (decimal)AntiStompOverflowVigor,
                creature,
                cardSource);
        }
    }

    /// <summary>失去指定层数考子（不会转为反踩）。</summary>
    public static async Task LoseKaozi(PlayerChoiceContext ctx, Player? player, int amount)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        var kaozi = creature.GetPower<FusionKaoziPower>();
        if (kaozi is null || kaozi.Amount <= 0)
            return;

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
    }

    /// <summary>失去指定层数反踩（不会转为考子）。</summary>
    public static async Task LoseAntiStomp(PlayerChoiceContext ctx, Player? player, int amount)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        var anti = creature.GetPower<FusionAntiStompPower>();
        if (anti is null || anti.Amount <= 0)
            return;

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
    }

    /// <summary>兜底归一化：防止绕过入口直接 Apply 导致双极并存或未结算溢流。</summary>
    internal static async Task NormalizePolarity(PlayerChoiceContext ctx, Player? player)
    {
        if (_mutatingPolarity || player?.Creature is not { } creature)
            return;

        int kaoziTriggers = 0;
        int antiTriggers = 0;
        AbstractModel? kaoziSource = null;

        _mutatingPolarity = true;
        try
        {
            var kaozi = creature.GetPower<FusionKaoziPower>();
            var anti = creature.GetPower<FusionAntiStompPower>();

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
                {
                    await PowerCmd.Remove(kaozi);
                    kaozi = null;
                }
                else
                {
                    kaozi.SetAmount(remKaozi);
                }

                if (remAnti <= 0)
                {
                    await PowerCmd.Remove(anti);
                    anti = null;
                }
                else
                {
                    anti.SetAmount(remAnti);
                }
            }

            if (IsPlayerTurn(player) && kaozi is { Amount: >= OverflowThreshold })
            {
                kaoziSource = kaozi;
                kaoziTriggers = ConsumeOverflow(kaozi);
                if (kaoziTriggers > 0)
                    PolarityBarUI.NotifyOverflow(player, isKaozi: true);
            }

            if (IsPlayerTurn(player) && anti is { Amount: >= OverflowThreshold })
            {
                antiTriggers = ConsumeOverflow(anti);
                if (antiTriggers > 0)
                    PolarityBarUI.NotifyOverflow(player, isKaozi: false);
            }
        }
        finally
        {
            _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        if (antiTriggers > 0)
        {
            await PowerCmd.Apply<VigorPower>(
                ctx,
                creature,
                antiTriggers * (decimal)AntiStompOverflowVigor,
                creature,
                null);
        }

        if (kaoziTriggers > 0)
            await CultivateSystem.EnqueueOptionalHandCultivate(ctx, player, kaoziTriggers, kaoziSource);
    }
}
