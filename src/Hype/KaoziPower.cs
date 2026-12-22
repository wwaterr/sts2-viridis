using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Hype;

public sealed class FusionKaoziPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    /// <summary>隐藏原生状态栏图标，统一由血条上方极性滑条展示。</summary>
    protected override bool IsVisibleInternal => false;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_KAOZI_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_KAOZI_POWER.description");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/kaozi.ctex", "res://Viridis/images/powers/kaozi.ctex");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        // 回合外若因某些效果导致考子 >= 10，先检定溢流并将可选栽培合并进回合开始批次。
        await HypeSystem.ResolveKaoziOverflow(choiceContext, player, this, forceResolveEvenOffTurn: true);

        int stacks = Amount;
        if (stacks <= 0)
            return;

        if (HypeSystem.TryClaimKaoziTurnStartViewer(player))
            HypeSystem.Add(player, stacks);

        await HypeSystem.LoseKaozi(choiceContext, player, 1);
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
