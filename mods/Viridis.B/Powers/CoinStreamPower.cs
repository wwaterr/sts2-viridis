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
public sealed class CoinStreamPower : ModPowerTemplate
{
    public override LocString Title => new("powers", "VIRIDIS_POWER_COIN_STREAM_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_COIN_STREAM_POWER.description");

    public override PowerType Type => PowerType.None;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/coin_stream.ctex", "res://Viridis/images/powers/coin_stream.ctex");

    /// <summary>同接增加时由 HypeSystem 调用。</summary>
    public async Task OnHypeGained(int amount)
    {
        if (amount <= 0 || Owner.Player is null)
            return;

        await PlayerCmd.GainGold(2m * Amount * amount, Owner.Player);
    }

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
            await PowerCmd.Remove(this);
    }
}
