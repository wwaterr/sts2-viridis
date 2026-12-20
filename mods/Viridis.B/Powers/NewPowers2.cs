using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Viridis.Cultivate;
using Viridis.Hype;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Powers;

/// <summary>雪松：被攻击命中后获得格挡。</summary>
public sealed class CedarPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/cedar.ctex", "res://Viridis/images/powers/cedar.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_CEDAR_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_CEDAR_POWER.description");

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || !props.HasFlag(ValueProp.Move))
            return;
        await CreatureCmd.GainBlock(Owner, Amount, ValueProp.Move, null);
    }
}

/// <summary>飞行：受到的攻击伤害减半；每次受到未被格挡的攻击伤害消耗 1 层，回合结束不衰减。</summary>
public sealed class FlightPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/flight.ctex", "res://Viridis/images/powers/flight.ctex");

    public override LocString Title => new("powers", "VIRIDIS_POWER_FLIGHT_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FLIGHT_POWER.description");

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
        => target == Owner && props.HasFlag(ValueProp.Move) ? 0.5m : 1m;

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || !props.HasFlag(ValueProp.Move) || result.UnblockedDamage <= 0m)
            return;
        await PowerCmd.Decrement(this);
    }
}

/// <summary>直播间皇帝：回合开始获得 3×层数 反踩、层数 能量并额外抽层数张牌。</summary>
public sealed class EmperorPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title => new("powers", "VIRIDIS_POWER_EMPEROR_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_EMPEROR_POWER.description");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/emperor.ctex", "res://Viridis/images/powers/emperor.ctex");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;
        await HypeSystem.GainAntiStomp(choiceContext, player, 3 * Amount);
        await PlayerCmd.GainEnergy(Amount, player);
        await CardPileCmd.Draw(choiceContext, Amount, player);
    }
}

/// <summary>养啥死啥：栽培后立即令该作物枯萎，回能并抽牌。</summary>
public sealed class OverwaterPower : CultivatePowerBase
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;
        var power = player.Creature.GetPower<CultivateFieldPower>();
        var target = power?.Pending.LastOrDefault(p => !p.Permanent);
        if (target is null)
            return;
        if (!await CultivateSystem.Wither(ctx, player, target))
            return;
        await PlayerCmd.GainEnergy(Amount, player);
        await CardPileCmd.Draw(ctx, Amount, player);
    }
}

/// <summary>Day0：下回合少抽 2×层数 张、少 2×层数 点能量。</summary>
public sealed class Day0Power : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title => new("powers", "VIRIDIS_POWER_DAY0_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_DAY0_POWER.description");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/day0.ctex", "res://Viridis/images/powers/day0.ctex");

    public override decimal ModifyHandDraw(Player player, decimal count)
        => player == Owner.Player ? Math.Max(0m, count - 2m * Amount) : count;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;
        await PlayerCmd.LoseEnergy(2m * Amount, player);
        await PowerCmd.Remove(this);
    }
}
