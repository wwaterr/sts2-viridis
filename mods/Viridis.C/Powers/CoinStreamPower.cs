using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Powers;

/// <summary>钢镚的临时收益：本回合同接每增加 1 点获得 2 金币，回合结束移除。</summary>
public sealed class FusionCoinStreamPower : ModPowerTemplate
{
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_COIN_STREAM_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_COIN_STREAM_POWER.description");

    public override PowerType Type => PowerType.None;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/B/images/powers/coin_stream.ctex", "res://Viridis/B/images/powers/coin_stream.ctex");

    /// <summary>同接增加时由 HypeSystem 调用。</summary>
    public async Task OnHypeGained(int amount)
    {
        if (amount <= 0 || Owner.Player is null)
            return;

        decimal earned = GoldWithinRange(Owner.Player, 2m * amount);
        if (earned > 0m)
            await PlayerCmd.GainGold(earned, Owner.Player);
    }

    // Gold is stored as a signed Int32, unlike the decimal command argument.
    internal static decimal GoldWithinRange(MegaCrit.Sts2.Core.Entities.Players.Player player, decimal amount)
        => Math.Min(amount, (decimal)int.MaxValue - player.Gold);

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
            await PowerCmd.Remove(this);
    }
}
