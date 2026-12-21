using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Characters;
using Viridis.Cultivate;

namespace Viridis.Hype;

/// <summary>
/// 考子：回合开始时获得 X 同接并失去 1 层考子（上限 7）；
/// 考子 > 3 时进入考子姿态：回合结束时栽培 1 张手牌。
/// 隐藏于 buff 栏，通过血条上方的姿态进度条显示。
/// </summary>
public sealed class FusionKaoziPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override bool IsVisibleInternal => false;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_KAOZI_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_KAOZI_POWER.description");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/B/images/powers/kaozi.ctex", "res://Viridis/B/images/powers/kaozi.ctex");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        int stacks = Amount;
        if (stacks <= 0)
            return;

        if (HypeSystem.TryClaimKaoziTurnStartViewer(player))
            HypeSystem.Add(player, stacks);

        await HypeSystem.LoseKaozi(choiceContext, player, 1);
    }

    public override async Task BeforeSideTurnEndEarly(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return;

        if (Owner.Player is not { } player || Amount <= HypeSystem.StanceThreshold)
            return;

        if (!HypeSystem.TryClaimKaoziStanceTrigger(player))
            return;

        if (await CultivateSystem.CultivateFromHand(choiceContext, player, this))
            LeafCompanion.Nod(player);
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
