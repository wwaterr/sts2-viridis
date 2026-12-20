using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Hype;

/// <summary>
/// 反踩：回合开始时获得 X 点活力并失去 1 层反踩（上限 7）；
/// 反踩 > 3 时进入黑子姿态：每受击一次（含被格挡/未格挡伤害，不含体力流失）获得 X 点同接。
/// 隐藏于 buff 栏，通过血条上方的姿态进度条显示。
/// </summary>
public sealed class AntiStompPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override bool IsVisibleInternal => false;

    public override LocString Title => new("powers", "VIRIDIS_POWER_ANTI_STOMP_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_ANTI_STOMP_POWER.description");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/anti_stomp.ctex", "res://Viridis/images/powers/anti_stomp.ctex");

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

        if (Amount > HypeSystem.StanceThreshold && HypeSystem.IsHaterHitDamage(result, props))
            HypeSystem.Add(player, Amount * HypeSystem.HaterStanceHitViewerPerStack);

        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        int stacks = Amount;
        if (stacks <= 0)
            return;

        int vigorGain = stacks * HypeSystem.AntiStompVigorPerStack;
        if (vigorGain > 0 && HypeSystem.TryClaimAntiStompTurnStartVigor(player))
            await PowerCmd.Apply<VigorPower>(choiceContext, player.Creature, vigorGain, player.Creature, null);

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
