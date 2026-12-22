using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Viridis.Cards;
using Viridis.Cultivate;
using Viridis.Hype;

namespace Viridis.Powers;

/// <summary>Vine Entangle's temporary Strength loss.</summary>
public sealed class FusionViridisTempStrengthDownPower : TemporaryStrengthPower
{
    public override AbstractModel OriginModel => ModelDb.Card<VineEntangle>();

    protected override bool IsPositive => false;
}

/// <summary>Thorns' temporary Thorns, removed after the owner's next turn.</summary>
public sealed class FusionViridisTempThornsPower : TemporaryThornsPower
{
    public override AbstractModel OriginModel => ModelDb.Card<Thorns>();
}

/// <summary>自由搏击：直到下回合开始，每次触发荆棘时获得反踩。</summary>
public sealed class FusionThornsAntiStompPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task BeforeDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || dealer is null || dealer == Owner || Owner.Player is not { } player)
            return;

        if (Owner.GetPower<ThornsPower>() is not { Amount: > 0 })
            return;

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unpowered))
            return;

        Flash();
        await HypeSystem.GainAntiStomp(choiceContext, player, Amount, null);
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player == Owner.Player)
            await PowerCmd.Remove(this);
    }
}
