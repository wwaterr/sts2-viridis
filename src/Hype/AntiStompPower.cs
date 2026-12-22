using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Hype;

public sealed class FusionAntiStompPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    /// <summary>隐藏原生状态栏图标，统一由血条上方极性滑条展示。</summary>
    protected override bool IsVisibleInternal => false;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_ANTI_STOMP_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_ANTI_STOMP_POWER.description");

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
        // 受到任何非 0 伤害（含完全格挡与生命流失）时，获得层数一半（0.5 精度，不取整）的同接。
        if (target == Owner && Owner.Player is { } player && Amount > 0 &&
            (result.TotalDamage > 0 || result.BlockedDamage > 0 || result.UnblockedDamage > 0))
            HypeSystem.AddHalf(player, Amount);

        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        await HypeSystem.ResolveAntiStompOverflow(choiceContext, player, this);

        int stacks = Amount;
        if (stacks <= 0)
            return;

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
