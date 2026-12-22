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

    public void RegisterHarvest() => HarvestCount++;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    /// <summary>内部计数器，不显示在角色能力栏。</summary>
    protected override bool IsVisibleInternal => false;

    /// <summary>回合结束时更新倒计时，不在此刻收获。</summary>
    public override Task BeforeSideTurnEndVeryEarly(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner) || Pending.Count == 0)
            return Task.CompletedTask;

        foreach (var p in Pending.Where(p => !p.Permanent))
            p.TurnsLeft = Math.Max(0, p.TurnsLeft - 1);

        if (Owner.Player is { } player)
            CultivatePileUI.Refresh(player);

        return Task.CompletedTask;
    }

    /// <summary>老农形态在回合开始生长，Grow 已包含收获，避免重复结算。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player || Pending.Count == 0)
            return;

        int growth = Owner.GetPower<FusionFarmerFormPower>()?.Amount ?? 0;
        if (growth > 0)
            await CultivateSystem.Grow(choiceContext, player, growth);
        else
            await CultivateSystem.HarvestAll(choiceContext, player, this);

        // 收获后刷新栽培区显示
        CultivatePileUI.Refresh(player);
    }

    /// <summary>永久栽培牌在己方回合结束时再触发一次。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return;

        if (!Pending.Any(p => p.Permanent))
            return;

        var player = Owner.Player;
        if (player is null)
            return;

        await CultivateSystem.TriggerPermanents(choiceContext, player, this);
    }
}
