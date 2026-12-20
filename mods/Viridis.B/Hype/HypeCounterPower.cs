using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cultivate;

namespace Viridis.Hype;

/// <summary>本回合已经累计的同接数；回合结束时清零。</summary>
public sealed class HypeCounterPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override bool IsVisibleInternal => false;

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Owner.Player is null || cardPlay.Card.Owner != Owner.Player)
            return Task.CompletedTask;

        HypeSystem.Add(Owner.Player, 1);
        return Task.CompletedTask;
    }

    /// <summary>回合结束阶段，在所有 BeforeSideTurnEndEarly 结束后用实时有效的 HookPlayerChoiceContext 统一弹出栽培多选。</summary>
    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner) || Owner.Player is not { } player)
            return;

        if (CultivateSystem.HasPendingHandCultivate(player))
            await CultivateSystem.FlushPendingHandCultivate(choiceContext, player);
    }

    public override Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return Task.CompletedTask;

        SetAmount(0);
        if (Owner.Player is not null)
            HypeCounterUI.Refresh(Owner.Player);

        return Task.CompletedTask;
    }
}
