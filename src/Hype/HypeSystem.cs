using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Viridis.Cards;
using Viridis.Characters;
using Viridis.Config;
using Viridis.Powers;

namespace Viridis.Hype;

/// <summary>同接、考子与反踩。两种层数互相抵消，量值由游戏原生能力系统保存。</summary>
public static class HypeSystem
{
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

    public static int GetAmount(Player? player)
        => player?.Creature?.GetPower<FusionHypeCounterPower>()?.Amount ?? 0;

    public static int KaoziStacks(Player? player)
        => player?.Creature?.GetPower<FusionKaoziPower>()?.Amount ?? 0;

    public static int AntiStompStacks(Player? player)
        => player?.Creature?.GetPower<FusionAntiStompPower>()?.Amount ?? 0;

    internal static string LeafMood(Player? player)
        => KaoziStacks(player) > 0 ? "happy" : AntiStompStacks(player) > 0 ? "angry" : "calm";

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

        power?.SetAmount(0);
        HypeCounterUI.Refresh(player);
    }

    public static void Add(Player? player, int amount)
    {
        if (player is null || amount <= 0)
            return;

        // 红sc 在手牌中时，无法获得同接
        if (player.PlayerCombatState?.Hand.Cards.Any(c => c is RedSuperChat) == true)
            return;

        var power = player.Creature?.GetPower<FusionHypeCounterPower>();
        if (power is null)
            return;

        // PowerModel.SetAmount may clamp large totals. Pay for actual gains.
        int before = power.Amount;
        power.SetAmount((int)Math.Min(int.MaxValue, (long)before + amount));
        amount = power.Amount - before;
        if (amount <= 0)
            return;
        HypeCounterUI.Refresh(player);

        var coinStream = player.Creature?.GetPower<FusionCoinStreamPower>();
        if (coinStream is not null)
            TaskHelper.RunSafely(coinStream.OnHypeGained(amount));
    }

    /// <summary>消耗并返回当前全部同接计数。</summary>
    public static int ConsumeViewer(Player? player)
    {
        var power = player?.Creature?.GetPower<FusionHypeCounterPower>();
        if (power is null || power.Amount <= 0)
            return 0;

        int amount = power.Amount;
        power.SetAmount(0);
        HypeCounterUI.Refresh(player);
        return amount;
    }

    /// <summary>完整模式下失去考子时，每点获得 1 点格挡。</summary>
    private static async Task GrantBlockForKaoziLoss(Player player, int amount)
    {
        if (!ViridisSettings.IsFullHypeMode || amount <= 0)
            return;

        await CreatureCmd.GainBlock(player.Creature, amount, ValueProp.Unpowered, null);
    }

    /// <summary>完整模式下失去反踩时，每点获得 1 点活力。</summary>
    private static async Task GrantVigorForAntiStompLoss(PlayerChoiceContext ctx, Player player, int amount)
    {
        if (!ViridisSettings.IsFullHypeMode || amount <= 0)
            return;

        await PowerCmd.Apply<VigorPower>(ctx, player.Creature, amount, player.Creature, null);
    }

    /// <summary>失去所有考子和反踩，返回累计失去的层数。</summary>
    public static async Task<int> ClearPolarity(PlayerChoiceContext ctx, Player? player)
    {
        if (player?.Creature is not { } creature)
            return 0;

        int removed = 0;
        int removedKaozi = 0;
        int removedAnti = 0;

        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            if (creature.GetPower<FusionKaoziPower>() is { } kaozi)
            {
                removedKaozi = Math.Max(0, kaozi.Amount);
                removed += removedKaozi;
                await PowerCmd.Remove(kaozi);
            }
            if (creature.GetPower<FusionAntiStompPower>() is { } anti)
            {
                removedAnti = Math.Max(0, anti.Amount);
                removed += removedAnti;
                await PowerCmd.Remove(anti);
            }

            await GrantBlockForKaoziLoss(player, removedKaozi);
            await GrantVigorForAntiStompLoss(ctx, player, removedAnti);
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }

        return removed;
    }

    /// <summary>反转考子/反踩极性：清除现有层数后互换；清除时会正常触发失去考子/反踩的格挡与活力效果。</summary>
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

    /// <summary>刷新依赖考子/反踩层数的 UI 与动态耗能卡（如红色钢镚）。</summary>
    public static void RefreshPolarityDependents(Player? player)
    {
        if (player is null)
            return;

        HypeCounterUI.Refresh(player);
        LeafCompanion.Refresh(player);

        var hand = player.PlayerCombatState?.Hand;
        if (hand is null)
            return;

        foreach (var card in hand.Cards)
        {
            if (card is RedCoin)
                card.InvokeEnergyCostChanged();
        }
    }

    /// <summary>获得考子：处在反踩时翻倍；有反踩且拥有本质调情时改为获得反踩；否则先抵消反踩，剩余部分计入考子。</summary>
    public static async Task GainKaozi(
        PlayerChoiceContext ctx,
        Player? player,
        int amount,
        CardModel? cardSource = null)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        var antiPower = creature.GetPower<FusionAntiStompPower>();
        // 完整模式下处在反踩时，获得考子翻倍。
        if (ViridisSettings.IsFullHypeMode && antiPower is { Amount: > 0 })
            amount *= 2;

        bool flirting = creature.GetPower<FusionEssentialFlirtingPower>() is not null;
        if (antiPower is { Amount: > 0 } && flirting)
        {
            bool outer = !_mutatingPolarity;
            if (outer)
                _mutatingPolarity = true;

            try
            {
                // 将要抵消反踩时，改为获得反踩。
                await PowerCmd.Apply<FusionAntiStompPower>(ctx, creature, amount, creature, cardSource);
            }
            finally
            {
                if (outer)
                    _mutatingPolarity = false;
                RefreshPolarityDependents(player);
            }
            return;
        }

        bool outerNormal = !_mutatingPolarity;
        if (outerNormal)
            _mutatingPolarity = true;

        try
        {
            if (antiPower is { Amount: > 0 })
            {
                int cancel = Math.Min(antiPower.Amount, amount);
                amount -= cancel;
                if (antiPower.Amount - cancel <= 0)
                    await PowerCmd.Remove(antiPower);
                else
                    antiPower.SetAmount(antiPower.Amount - cancel);
                await GrantVigorForAntiStompLoss(ctx, player, cancel);
            }

            if (amount > 0)
            {
                await PowerCmd.Apply<FusionKaoziPower>(ctx, creature, amount, creature, cardSource);
            }
        }
        finally
        {
            if (outerNormal)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }
    }

    /// <summary>获得反踩：处在考子时翻倍；有考子且拥有本质调情时改为获得考子；否则先抵消考子，剩余计入反踩。</summary>
    public static async Task GainAntiStomp(
        PlayerChoiceContext ctx,
        Player? player,
        int amount,
        CardModel? cardSource = null)
    {
        if (player?.Creature is not { } creature || amount <= 0)
            return;

        var kaoziPower = creature.GetPower<FusionKaoziPower>();
        // 完整模式下处在考子时，获得反踩翻倍。
        if (ViridisSettings.IsFullHypeMode && kaoziPower is { Amount: > 0 })
            amount *= 2;

        bool flirting = creature.GetPower<FusionEssentialFlirtingPower>() is not null;
        if (kaoziPower is { Amount: > 0 } && flirting)
        {
            bool outer = !_mutatingPolarity;
            if (outer)
                _mutatingPolarity = true;

            try
            {
                // 将要抵消考子时，改为获得考子。
                await PowerCmd.Apply<FusionKaoziPower>(ctx, creature, amount, creature, cardSource);
            }
            finally
            {
                if (outer)
                    _mutatingPolarity = false;
                RefreshPolarityDependents(player);
            }
            return;
        }

        bool outerNormal = !_mutatingPolarity;
        if (outerNormal)
            _mutatingPolarity = true;

        try
        {
            if (kaoziPower is { Amount: > 0 })
            {
                int cancel = Math.Min(kaoziPower.Amount, amount);
                amount -= cancel;
                if (kaoziPower.Amount - cancel <= 0)
                    await PowerCmd.Remove(kaoziPower);
                else
                    kaoziPower.SetAmount(kaoziPower.Amount - cancel);
                await GrantBlockForKaoziLoss(player, cancel);
            }

            if (amount > 0)
            {
                await PowerCmd.Apply<FusionAntiStompPower>(ctx, creature, amount, creature, cardSource);
            }
        }
        finally
        {
            if (outerNormal)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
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

        int lost = Math.Min(amount, kaozi.Amount);

        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            if (kaozi.Amount <= amount)
                await PowerCmd.Remove(kaozi);
            else
                kaozi.SetAmount(kaozi.Amount - amount);
            await GrantBlockForKaoziLoss(player, lost);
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

        int lost = Math.Min(amount, anti.Amount);

        bool outer = !_mutatingPolarity;
        if (outer)
            _mutatingPolarity = true;

        try
        {
            if (anti.Amount <= amount)
                await PowerCmd.Remove(anti);
            else
                anti.SetAmount(anti.Amount - amount);
            await GrantVigorForAntiStompLoss(ctx, player, lost);
        }
        finally
        {
            if (outer)
                _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }
    }

    /// <summary>兜底归一化：防止绕过入口直接 Apply 导致双极并存。</summary>
    internal static async Task NormalizePolarity(PlayerChoiceContext ctx, Player? player)
    {
        if (_mutatingPolarity || player?.Creature is not { } creature)
            return;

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
                    await PowerCmd.Remove(kaozi);
                else
                    kaozi.SetAmount(remKaozi);

                if (remAnti <= 0)
                    await PowerCmd.Remove(anti);
                else
                    anti.SetAmount(remAnti);

                await GrantBlockForKaoziLoss(player, cancel);
                await GrantVigorForAntiStompLoss(ctx, player, cancel);
            }
        }
        finally
        {
            _mutatingPolarity = false;
            RefreshPolarityDependents(player);
        }
    }
}
