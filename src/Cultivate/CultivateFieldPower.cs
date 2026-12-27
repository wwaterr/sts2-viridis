using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;

namespace Viridis.Cultivate;

/// <summary>挂在玩家身上的能力：记录已栽培的牌与倒计时。</summary>
public sealed class FusionCultivateFieldPower : PowerModel
{
    public List<Planting> Pending => GetInternalData<List<Planting>>();

    protected override object InitInternalData() => new List<Planting>();

    /// <summary>本场战斗累计收获的牌数（含先古牌的两张）。</summary>
    public int HarvestCount { get; private set; }

    /// <summary>本场战斗累计栽培的牌数。</summary>
    public int CultivateCount { get; private set; }

    public void RegisterHarvest() => HarvestCount++;

    public void RegisterCultivate() => CultivateCount++;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    /// <summary>内部计数器，不显示在角色能力栏。</summary>
    protected override bool IsVisibleInternal => false;

    /// <summary>回合结束时更新倒计时，不在此刻转为待收获。</summary>
    public override Task BeforeSideTurnEndVeryEarly(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return Task.CompletedTask;

        if (Pending.Count == 0)
            return Task.CompletedTask;

        foreach (var p in Pending.Where(p => !p.Permanent && !p.IsReady))
            p.TurnsLeft = Math.Max(0, p.TurnsLeft - 1);

        if (Owner.Player is { } player)
            CultivatePileUI.Refresh(player);

        return Task.CompletedTask;
    }

    /// <summary>回合开始时将倒计时为 0 的牌转为待收获；老农形态额外执行生长。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player || Pending.Count == 0)
            return;

        int growth = Owner.GetPower<FusionFarmerFormPower>()?.Amount ?? 0;
        if (growth > 0)
            await CultivateSystem.Grow(choiceContext, player, growth);
        else
            await CultivateSystem.MatureAll(choiceContext, player, this);

        // 刷新栽培区与待收获显示
        CultivatePileUI.Refresh(player);
    }

    private bool _harvestBlockedAtTurnEnd;

    /// <summary>己方回合结束时：先记录《忘记浇水！》是否阻止收获，再决定自动收获或枯萎。</summary>
    public override Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && participants.Contains(Owner) && Owner.Player is { } player)
            _harvestBlockedAtTurnEnd = _harvestBlockedAtTurnEnd || CultivateSystem.IsHarvestBlocked(player);

        return Task.CompletedTask;
    }

    public override Task BeforeFlush(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == Owner.Player)
            _harvestBlockedAtTurnEnd = _harvestBlockedAtTurnEnd || CultivateSystem.IsHarvestBlocked(player);

        return Task.CompletedTask;
    }

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return;

        var player = Owner.Player;
        if (player is null)
            return;

        bool blocked = _harvestBlockedAtTurnEnd || CultivateSystem.IsHarvestBlocked(player);
        _harvestBlockedAtTurnEnd = false;

        CultivatePileUI.CancelActivePlay();

        if (Pending.Any(p => p.IsReady))
        {
            if (blocked)
                await CultivateSystem.WitherReadyCards(choiceContext, player, this);
            else
                await CultivateSystem.AutoHarvestReadyToDiscard(choiceContext, player, this);
        }

        if (Pending.Any(p => p.Permanent))
            await CultivateSystem.TriggerPermanents(choiceContext, player, this);

        CultivatePileUI.Refresh(player);
    }
}
