using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace Viridis.Hype;

/// <summary>本回合已经累计的同接数；回合结束时清零。</summary>
public sealed class FusionHypeCounterPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override bool IsVisibleInternal => false;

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

    // Track real plays separately from permanent plants, which attack without a CardPlay.
    private Dictionary<CardModel, CurlUpPower?>? _curlChecks;

    public override Task BeforeCardPlayed(CardPlay play)
    {
        if (play.Player == Owner.Player && Owner.CombatState?.Enemies.Any(e =>
            e.Monster is LouseProgenitor && e.GetPower<CurlUpPower>() != null) == true)
            (_curlChecks ??= new())[play.Card] = null;
        return Task.CompletedTask;
    }

    public override Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer,
        DamageResult result, ValueProp props, Creature target, CardModel? cardSource)
    {
        if (dealer == Owner && cardSource != null && _curlChecks?.ContainsKey(cardSource) == true &&
            props.IsPoweredAttack() && target.Monster is LouseProgenitor &&
            target.GetPower<CurlUpPower>() is { } curl)
            _curlChecks[cardSource] = curl;
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayedLate(PlayerChoiceContext ctx, CardPlay play)
    {
        // Vanilla normally removes CurlUp in AfterCardPlayed. Only repair a stranded instance.
        if (_curlChecks == null || !_curlChecks.Remove(play.Card, out var curl) || curl == null ||
            curl.Owner is not { IsAlive: true, Monster: LouseProgenitor louse } target ||
            target.GetPower<CurlUpPower>() != curl)
            return;

        Log.Info($"[Viridis] Recovering missed Curl Up after {play.Card.Id}, block={curl.Amount}");
        SfxCmd.Play(LouseProgenitor.curlSfx);
        await CreatureCmd.TriggerAnim(target, LouseProgenitor.curlTrigger, 0.25f);
        await CreatureCmd.GainBlock(target, curl.Amount, ValueProp.Unpowered, null);
        louse.Curled = true;
        await PowerCmd.Remove(curl);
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
