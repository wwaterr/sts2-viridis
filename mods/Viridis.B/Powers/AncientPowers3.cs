using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Powers;

/// <summary>桑葚：下个回合结束时对所有敌人造成延迟伤害（按回合队列结算，连续打出不会提前引爆）。</summary>
public sealed class MangoPower : ModPowerTemplate
{
    private sealed class MangoEntry
    {
        public int TurnsLeft;
        public decimal Damage;
    }

    private List<MangoEntry> Entries => GetInternalData<List<MangoEntry>>();

    protected override object InitInternalData() => new List<MangoEntry>();

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/mango.ctex", "res://Viridis/images/powers/mango.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_MANGO_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_MANGO_POWER.description");

    public void AddDelayedDamage(decimal damage)
    {
        if (damage <= 0m)
            return;

        Entries.Add(new MangoEntry { TurnsLeft = 1, Damage = damage });
        SetAmount((int)Entries.Sum(e => e.Damage));
    }

    public override Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == Owner.Player)
        {
            foreach (var entry in Entries)
                entry.TurnsLeft--;
        }

        return Task.CompletedTask;
    }

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return;

        var due = Entries.Where(e => e.TurnsLeft <= 0).ToList();
        if (due.Count == 0)
            return;

        decimal total = due.Sum(e => e.Damage);
        if (total > 0m && Owner.CombatState?.HittableEnemies is { } enemies)
        {
            foreach (var enemy in enemies.ToList())
                await CreatureCmd.Damage(choiceContext, enemy, total, ValueProp.Move, Owner);
        }

        foreach (var entry in due)
            Entries.Remove(entry);

        if (Entries.Count == 0)
            await PowerCmd.Remove(this);
        else
            SetAmount((int)Entries.Sum(e => e.Damage));
    }
}

/// <summary>红豆杉：本回合被攻击命中后，下回合开始获得能量并抽牌（重复打出叠加，不清空已累计受击次数）。</summary>
public sealed class YewPower : ModPowerTemplate
{
    private sealed class YewData
    {
        public int ActiveCopies;
        public int PendingReward;
    }

    private YewData Data => GetInternalData<YewData>();

    protected override object InitInternalData() => new YewData();

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/yew.ctex", "res://Viridis/images/powers/yew.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_YEW_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_YEW_POWER.description");

    public void AddCopy()
    {
        Data.ActiveCopies++;
        SetAmount(Data.PendingReward);
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target == Owner && dealer is not null && dealer != Owner && props.HasFlag(ValueProp.Move))
        {
            Data.PendingReward += Math.Max(1, Data.ActiveCopies);
            SetAmount(Data.PendingReward);
        }
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        var reward = Data.PendingReward;
        Data.PendingReward = 0;
        Data.ActiveCopies = 0;
        if (reward > 0)
        {
            await PlayerCmd.GainEnergy(reward, player);
            await CardPileCmd.Draw(choiceContext, reward, player);
        }

        await PowerCmd.Remove(this);
    }
}

/// <summary>长叶肾蕨：本场战斗中所有长叶肾蕨的伤害加成。</summary>
public sealed class LongLeafFernPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/long_leaf_fern.ctex", "res://Viridis/images/powers/long_leaf_fern.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_LONG_LEAF_FERN_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_LONG_LEAF_FERN_POWER.description");
}
