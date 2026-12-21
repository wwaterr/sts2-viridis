using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Characters;
using Viridis.Cultivate;

namespace Viridis.Hype;

/// <summary>
/// 反踩：每受到一次伤害获得 1 同接；回合开始时失去 1 层反踩（上限 7）；
/// 反踩 > 3 时进入黑子姿态：回合开始时枯萎 1 以获得 X 临时力量。
/// 隐藏于 buff 栏，通过血条上方的姿态进度条显示。
/// </summary>
public sealed class FusionAntiStompPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override bool IsVisibleInternal => false;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_ANTI_STOMP_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_ANTI_STOMP_POWER.description");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/B/images/powers/anti_stomp.ctex", "res://Viridis/B/images/powers/anti_stomp.ctex");

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner.Player is not { } player)
            return Task.CompletedTask;

        if (result.TotalDamage > 0 || result.BlockedDamage > 0 || result.UnblockedDamage > 0)
            HypeSystem.Add(player, 1);

        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        int stacks = Amount;
        if (stacks <= 0)
            return;

        if (stacks > HypeSystem.StanceThreshold && HypeSystem.TryClaimHaterStanceTrigger(player))
        {
            // The same Wither notification pays for active cards and this automatic trigger.
            await CultivateSystem.WitherExact(choiceContext, player, 1);
        }

        await HypeSystem.LoseAntiStomp(choiceContext, player, 1);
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
