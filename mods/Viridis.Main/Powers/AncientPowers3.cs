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
public sealed class MangoPower : ModPowerTemplate
{
    private bool _ready;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/mango.ctex", "res://Viridis/images/powers/mango.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_MANGO_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_MANGO_POWER.description");

    public override Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == Owner.Player)
            _ready = true;
        return Task.CompletedTask;
    }

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (!_ready || side != CombatSide.Player || !participants.Contains(Owner))
            return;

        if (Owner.CombatState?.HittableEnemies is { } enemies)
        {
            foreach (var enemy in enemies.ToList())
                await CreatureCmd.Damage(choiceContext, enemy, Amount, ValueProp.Move, Owner);
        }

        await PowerCmd.Remove(this);
    }
}

/// <summary>红豆杉：本回合被攻击命中后，下回合开始获得能量并抽牌。</summary>
public sealed class YewPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/yew.ctex", "res://Viridis/images/powers/yew.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_YEW_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_YEW_POWER.description");

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target == Owner && dealer is not null && dealer != Owner && props.HasFlag(ValueProp.Move))
            SetAmount(Amount + 1);
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        var hits = Amount;
        if (hits > 0)
        {
            await PlayerCmd.GainEnergy(hits, player);
            await CardPileCmd.Draw(choiceContext, hits, player);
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
