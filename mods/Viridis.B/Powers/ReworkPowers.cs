using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using Viridis.Cultivate;
using Viridis.Hype;

namespace Viridis.Powers;

/// <summary>她在和谁说话😰：每当回合结束前同接达到阈值，次回合开始时生长 1 并栽培 1。</summary>
public sealed class WhoIsSheTalkingToPower : CultivatePowerBase
{
    private int _pendingTriggers;

    public List<int> Thresholds => GetInternalData<List<int>>();

    protected override object InitInternalData() => new List<int>();

    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Description
    {
        get
        {
            var desc = new LocString("powers", "VIRIDIS_POWER_WHO_IS_SHE_TALKING_TO_POWER.description");
            int minThreshold = Thresholds.Count > 0 ? Thresholds.Min() : 8;
            desc.Add("Threshold", minThreshold);
            return desc;
        }
    }

    public void AddThreshold(int threshold)
    {
        Thresholds.Add(threshold);
        SetAmount(Thresholds.Count);
        Flash();
    }

    public override Task BeforeSideTurnEnd(
        PlayerChoiceContext ctx,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner) || Owner.Player is not { } player)
            return Task.CompletedTask;

        int viewer = HypeSystem.GetAmount(player);
        _pendingTriggers = Thresholds.Count(t => viewer >= t);
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player || _pendingTriggers <= 0)
            return;

        int count = _pendingTriggers;
        _pendingTriggers = 0;

        Flash();
        await CultivateSystem.Grow(ctx, player, count);
        await CultivateSystem.CultivateMultiple(ctx, player, this, count);
    }
}

/// <summary>绝泪之物：在你的回合开始时，获得等同于层数的反踩。</summary>
public sealed class PteridophyteTearsPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player == Owner.Player)
            await HypeSystem.GainAntiStomp(ctx, player, Amount);
    }
}

/// <summary>看着像某种竹芋：处于黑听姿态时，攻击伤害翻倍，视为同时处于lv4考子姿态和lv4黑子姿态。</summary>
public sealed class LooksLikeCalatheaPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Single;

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || !props.HasFlag(ValueProp.Move))
            return 1m;

        if (cardSource is not null && cardSource.Type != CardType.Attack)
            return 1m;

        if (Owner.Player is not { } player || !HypeSystem.IsInLurkingStance(player))
            return 1m;

        return 2m;
    }

    public override async Task BeforeSideTurnEndEarly(
        PlayerChoiceContext ctx,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner) || Owner.Player is not { } player)
            return;

        if (!HypeSystem.IsInLurkingStance(player) || !HypeSystem.TryClaimKaoziStanceTrigger(player))
            return;

        Flash();
        await CultivateSystem.CultivateFromHand(ctx, player, this);
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext ctx,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner.Player is not { } player)
            return Task.CompletedTask;

        if (!HypeSystem.IsInLurkingStance(player))
            return Task.CompletedTask;

        if (HypeSystem.IsHaterHitDamage(result, props))
        {
            int viewerGain = HypeSystem.EffectiveAntiStompLevel(player) * HypeSystem.HaterStanceHitViewerPerStack;
            Flash();
            HypeSystem.Add(player, viewerGain);
        }

        return Task.CompletedTask;
    }
}

/// <summary>琵琶曲：本回合将你格挡掉的伤害反弹给攻击者。</summary>
public sealed class PipaMelodyPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Single;

    public override async Task AfterDamageReceived(
        PlayerChoiceContext ctx,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || dealer is null || dealer == Owner || !dealer.IsAlive)
            return;

        if (result.BlockedDamage <= 0)
            return;

        Flash();
        await CreatureCmd.Damage(ctx, dealer, result.BlockedDamage, ValueProp.Unpowered, Owner);
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player == Owner.Player)
            await PowerCmd.Remove(this);
    }
}

/// <summary>得意的农村入：每当你切换姿态，栽培 1。</summary>
public sealed class SmugVillagerPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public async Task OnStanceChanged(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        Flash();
        await CultivateSystem.CultivateMultiple(ctx, player, this, Amount);
    }
}

/// <summary>纪录片已报备：在接下来的若干回合开始时获得格挡。</summary>
public sealed class DocumentaryFiledPower : CultivatePowerBase
{
    public sealed class Entry
    {
        public int TurnsLeft;
        public decimal Block;
    }

    public List<Entry> Entries => GetInternalData<List<Entry>>();

    protected override object InitInternalData() => new List<Entry>();

    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Description
    {
        get
        {
            var desc = new LocString("powers", "VIRIDIS_POWER_DOCUMENTARY_FILED_POWER.description");
            decimal nextBlock = Entries.Where(e => e.TurnsLeft > 0).Sum(e => e.Block);
            desc.Add("NextBlock", nextBlock);
            return desc;
        }
    }

    public void AddSchedule(int turns, decimal block)
    {
        if (turns <= 0 || block <= 0m)
            return;

        Entries.Add(new Entry { TurnsLeft = turns, Block = block });
        SetAmount(Entries.Max(e => e.TurnsLeft));
        Flash();
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        decimal totalBlock = Entries.Where(e => e.TurnsLeft > 0).Sum(e => e.Block);
        if (totalBlock > 0m)
        {
            Flash();
            await Block(player, totalBlock);
        }

        foreach (var entry in Entries)
            entry.TurnsLeft--;

        Entries.RemoveAll(e => e.TurnsLeft <= 0);
        if (Entries.Count == 0)
            await PowerCmd.Remove(this);
        else
            SetAmount(Entries.Max(e => e.TurnsLeft));
    }
}

/// <summary>绿友会：下一回合开始时，所有其他玩家获得你收获的牌的复制品（按回合分桶队列结算）。</summary>
public sealed class GreenFriendsPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    private Dictionary<int, int> PendingByTurn => GetInternalData<Dictionary<int, int>>();

    protected override object InitInternalData() => new Dictionary<int, int>();

    public void AddForTurn(int targetTurn, int copies = 1)
    {
        if (copies <= 0)
            return;

        PendingByTurn[targetTurn] = PendingByTurn.GetValueOrDefault(targetTurn) + copies;
        SetAmount(PendingByTurn.Values.Sum());
    }

    public override async Task OnHarvested(PlayerChoiceContext ctx, Player player, CardModel card)
    {
        if (player != Owner.Player)
            return;

        int currentTurn = player.PlayerCombatState?.TurnNumber ?? -1;
        if (!PendingByTurn.TryGetValue(currentTurn, out int copies) || copies <= 0)
            return;

        var combat = player.Creature.CombatState;
        if (combat is null)
            return;

        var canonical = ModelDb.GetByIdOrNull<CardModel>(card.Id);
        if (canonical is null)
            return;

        var others = combat.Players.Where(p => p != player && p.Creature.IsAlive).ToList();
        if (others.Count == 0)
            return;

        Flash();
        foreach (var other in others)
        {
            for (int i = 0; i < copies; i++)
            {
                var copy = combat.CreateCard(canonical, other);
                if (card.IsUpgraded && copy.IsUpgradable)
                    CardCmd.Upgrade(copy, CardPreviewStyle.None);

                var otherHand = other.PlayerCombatState?.Hand;
                var dest = otherHand is not null && otherHand.Cards.Count < CardPile.MaxCardsInHand
                    ? PileType.Hand
                    : PileType.Discard;

                await CardPileCmd.AddGeneratedCardToCombat(copy, dest, other);
            }
        }
    }

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        int currentTurn = player.PlayerCombatState?.TurnNumber ?? -1;
        var expired = PendingByTurn.Keys.Where(t => t <= currentTurn).ToList();
        foreach (var key in expired)
            PendingByTurn.Remove(key);

        if (PendingByTurn.Count == 0)
            await PowerCmd.Remove(this);
        else
            SetAmount(PendingByTurn.Values.Sum());
    }
}

/// <summary>隐藏辅助能力：下个回合开始时将记录的牌返回手牌（用于「无穷无尽的卫！」）。</summary>
public sealed class ReturnCardNextTurnPower : PowerModel
{
    public List<CardModel> Cards => GetInternalData<List<CardModel>>();

    protected override object InitInternalData() => new List<CardModel>();

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    protected override bool IsVisibleInternal => false;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        var toReturn = Cards.ToList();
        Cards.Clear();

        var hand = player.PlayerCombatState?.Hand;
        foreach (var card in toReturn)
        {
            if (hand is null || hand.Cards.Count >= CardPile.MaxCardsInHand)
                break;

            if (card.Owner == player && card.Pile is { Type: PileType.Draw or PileType.Discard })
                await CardPileCmd.Add(card, PileType.Hand);
        }

        if (Cards.Count == 0)
            await PowerCmd.Remove(this);
    }
}
