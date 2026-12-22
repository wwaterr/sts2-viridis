using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace Viridis.Hype;

/// <summary>本回合已经累计的同接数（内部按 0.5 精度存储）；回合结束时清零。</summary>
public sealed class FusionHypeCounterPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override bool IsVisibleInternal => false;

    /// <summary>按 0.5 为最小单位保存的同接值（1 代表 0.5 点同接）。</summary>
    internal int HalfAmount { get; private set; }

    internal void SetHalfAmount(int half)
    {
        HalfAmount = Math.Max(0, half);
        SetAmount(HalfAmount / 2);
    }

    // Damage after all multipliers is converted to Int32 by CreatureCmd.
    // The hidden counter belongs only to this character in this combat.
    public override decimal ModifyDamageCap(
        Creature? target, MegaCrit.Sts2.Core.ValueProps.ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => dealer == Owner ? int.MaxValue : decimal.MaxValue;

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Owner.Player is null || cardPlay.Card.Owner != Owner.Player)
            return Task.CompletedTask;

        HypeSystem.Add(Owner.Player, 1);
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return Task.CompletedTask;

        SetHalfAmount(0);
        if (Owner.Player is not null)
            HypeCounterUI.Refresh(Owner.Player);

        return Task.CompletedTask;
    }
}
