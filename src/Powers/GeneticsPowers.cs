using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cards;
using Viridis.Cultivate;

namespace Viridis.Powers;

/// <summary>隐藏辅助能力：下回合开始时在手牌中加入一张《忘记浇水！》。</summary>
public sealed class FusionBigSleepNextTurnPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override bool IsVisibleInternal => false;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        int count = Math.Max(0, Amount);
        await PowerCmd.Remove(this);

        var combat = player.Creature?.CombatState;
        if (combat is null)
            return;

        for (int i = 0; i < count; i++)
        {
            try
            {
                var ftw = combat.CreateCard<ForgotToWater>(player);
                await CardPileCmd.AddGeneratedCardToCombat(ftw, PileType.Hand, player);
            }
            catch (Exception e)
            {
                Log.Error($"[BigSleep] add ForgotToWater failed: {e}");
            }
        }
    }
}

/// <summary>表观遗传：本回合内所有待收获牌首次打出耗能变为 0。</summary>
public sealed class FusionEpigeneticsPower : CultivatePowerBase
{
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && participants.Contains(Owner))
            await PowerCmd.Remove(this);
    }
}
