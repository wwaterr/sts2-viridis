using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Config;

namespace Viridis.Hype;

public sealed class FusionAntiStompPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override bool IsVisibleInternal => false;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_ANTI_STOMP_POWER.title");

    public override LocString Description => new("powers",
        ViridisSettings.IsFullHypeMode
            ? "VIRIDIS_POWER_FUSION_ANTI_STOMP_POWER.description"
            : "VIRIDIS_POWER_FUSION_ANTI_STOMP_POWER.simpleDescription");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/anti_stomp.ctex", "res://Viridis/images/powers/anti_stomp.ctex");

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        // Floor each damage event independently, including blocked hits and self-damage.
        if (target == Owner && Owner.Player is { } player && Amount > 0 &&
            (result.TotalDamage > 0 || result.BlockedDamage > 0 || result.UnblockedDamage > 0))
        {
            HypeSystem.Add(player, Amount / 2);
            await HypeSystem.LoseAntiStomp(choiceContext, player, 1);
        }
    }

    public override async Task AfterPowerAmountChanged(
        PlayerChoiceContext choiceContext,
        PowerModel power,
        decimal amount,
        Creature? applier,
        CardModel? cardSource)
    {
        if (!ReferenceEquals(power, this))
            return;

        if (Owner.Player is { } player)
            await HypeSystem.NormalizePolarity(choiceContext, player);
    }
}
