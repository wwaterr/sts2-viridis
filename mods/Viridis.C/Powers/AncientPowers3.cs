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

/// <summary>桑葚：下个回合结束时对所有敌人造成延迟伤害。</summary>
public sealed class FusionMangoPower : ModPowerTemplate
{

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/B/images/powers/mango.ctex", "res://Viridis/B/images/powers/mango.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_MANGO_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_MANGO_POWER.description");


    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        // 引擎在回合开始前记录层数。本回合新增的伤害留到下回合末。
        int due = Math.Min(AmountOnTurnStart, Amount);
        if (due <= 0 || side != CombatSide.Player || !participants.Contains(Owner))
            return;

        if (Owner.CombatState?.HittableEnemies is { } enemies)
        {
            foreach (var enemy in enemies.ToList())
                await CreatureCmd.Damage(choiceContext, enemy, due, ValueProp.Move, Owner);
        }

        if (Amount > due)
        {
            SetAmount(Amount - due);
            return;
        }
        await PowerCmd.Remove(this);
    }
}

/// <summary>红豆杉：本回合被攻击命中后，下回合开始获得能量并抽牌。</summary>
public sealed class FusionYewPower : ModPowerTemplate
{
    // Amount 始终显示待发奖励，新增副本只影响之后的受击。
    private sealed class YewData
    {
        public int ActiveCopies;
        public int PendingReward;
    }

    protected override object InitInternalData() => new YewData();

    internal void AddCopy()
    {
        var data = GetInternalData<YewData>();
        data.ActiveCopies++;
        SetAmount(data.PendingReward);
    }

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/B/images/powers/yew.ctex", "res://Viridis/B/images/powers/yew.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_YEW_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_YEW_POWER.description");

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
            var data = GetInternalData<YewData>();
            data.PendingReward += data.ActiveCopies;
            SetAmount(data.PendingReward);
        }
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        var hits = Amount;
        // 先移除，避免抽牌触发的新红豆杉和本次奖励一起被清除。
        await PowerCmd.Remove(this);
        if (hits > 0)
        {
            await PlayerCmd.GainEnergy(hits, player);
            await CardPileCmd.Draw(choiceContext, hits, player);
        }

    }
}

/// <summary>长叶肾蕨：本场战斗中所有长叶肾蕨的伤害加成。</summary>
public sealed class FusionLongLeafFernPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/B/images/powers/long_leaf_fern.ctex", "res://Viridis/B/images/powers/long_leaf_fern.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_LONG_LEAF_FERN_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_LONG_LEAF_FERN_POWER.description");
}
