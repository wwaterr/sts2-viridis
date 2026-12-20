using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;

namespace Viridis.Cultivate;

/// <summary>挂在玩家身上的能力：记录已栽培的牌与倒计时。</summary>
public sealed class CultivateFieldPower : PowerModel
{
    private sealed class CultivateFieldData
    {
        public List<Planting> Pending { get; } = new();
        public List<CardModel> HarvestedThisTurn { get; } = new();
    }

    public List<Planting> Pending => GetInternalData<CultivateFieldData>().Pending;

    protected override object InitInternalData() => new CultivateFieldData();

    /// <summary>本场战斗累计收获的牌数（含先古牌的两张）。</summary>
    public int HarvestCount { get; private set; }

    /// <summary>当前己方回合内已收获的主产物卡牌列表。</summary>
    public IReadOnlyList<CardModel> HarvestedThisTurn => GetInternalData<CultivateFieldData>().HarvestedThisTurn;

    public void RegisterHarvest() => HarvestCount++;

    internal void RegisterHarvestedThisTurn(CardModel card) => GetInternalData<CultivateFieldData>().HarvestedThisTurn.Add(card);

    internal void ClearHarvestedThisTurn() => GetInternalData<CultivateFieldData>().HarvestedThisTurn.Clear();

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    /// <summary>内部计数器，不显示在角色能力栏。</summary>
    protected override bool IsVisibleInternal => false;

    /// <summary>回合结束时先于考子姿态栽培更新倒计时，不在此刻收获。</summary>
    public override Task BeforeSideTurnEndVeryEarly(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner) || Pending.Count == 0)
            return Task.CompletedTask;

        var progress = 1 + (Owner.GetPower<FarmerFormPower>()?.Amount ?? 0);
        foreach (var p in Pending.Where(p => !p.Permanent))
            p.TurnsLeft = Math.Max(0, p.TurnsLeft - progress);

        if (Owner.Player is { } player)
            CultivatePileUI.Refresh(player);

        return Task.CompletedTask;
    }

    /// <summary>回合最早期清空上一回合记录的收获列表，保证早于 AfterPlayerTurnStart 收获触发。</summary>
    public override Task AfterPlayerTurnStartEarly(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == Owner.Player)
            ClearHarvestedThisTurn();

        return Task.CompletedTask;
    }

    /// <summary>回合开始时只负责收获倒计时已归 0 的牌。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player || Pending.Count == 0)
            return;

        await CultivateSystem.HarvestAll(choiceContext, player, this);

        // 收获后刷新栽培区显示
        CultivatePileUI.Refresh(player);
    }

    /// <summary>永久栽培牌在己方回合结束时再触发一次，并清空本回合收获列表。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return;

        ClearHarvestedThisTurn();

        if (!Pending.Any(p => p.Permanent))
            return;

        var player = Owner.Player;
        if (player is null)
            return;

        await CultivateSystem.TriggerPermanents(choiceContext, player, this);
    }
}
