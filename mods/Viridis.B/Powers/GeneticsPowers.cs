using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using Viridis.Cards;
using Viridis.Cultivate;

namespace Viridis.Powers;

/// <summary>隐藏辅助能力：下回合开始时自动再打出一次《复读名言》本次复读的那张牌。</summary>
public sealed class RepeatQuoteNextTurnPower : PowerModel
{
    public List<(ModelId CardId, bool Upgraded)> Pending => GetInternalData<List<(ModelId CardId, bool Upgraded)>>();

    protected override object InitInternalData() => new List<(ModelId CardId, bool Upgraded)>();

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    protected override bool IsVisibleInternal => false;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        var toPlay = Pending.ToList();
        Pending.Clear();

        var combat = player.Creature?.CombatState;
        if (combat is not null)
        {
            foreach (var (cardId, upgraded) in toPlay)
            {
                try
                {
                    var canonical = ModelDb.GetByIdOrNull<CardModel>(cardId);
                    if (canonical is null)
                        continue;

                    var copy = combat.CreateCard(canonical, player);
                    if (upgraded && copy.IsUpgradable)
                        CardCmd.Upgrade(copy, CardPreviewStyle.None);

                    await CardCmd.AutoPlay(ctx, copy, null);
                }
                catch (Exception e)
                {
                    Log.Error($"[RepeatQuote] delayed auto-play failed ({cardId}): {e}");
                }
            }
        }

        if (Pending.Count == 0)
            await PowerCmd.Remove(this);
    }
}

/// <summary>隐藏辅助能力：下回合开始时打出一张《厕纸（+）》，并在手牌中加入一张《忘记浇水！》。</summary>
public sealed class BigSleepNextTurnPower : PowerModel
{
    public List<bool> PendingUpgraded => GetInternalData<List<bool>>();

    protected override object InitInternalData() => new List<bool>();

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    protected override bool IsVisibleInternal => false;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        var toTrigger = PendingUpgraded.ToList();
        PendingUpgraded.Clear();

        var combat = player.Creature?.CombatState;
        if (combat is not null)
        {
            foreach (bool upgraded in toTrigger)
            {
                try
                {
                    var tp = combat.CreateCard<ToiletPaper>(player);
                    if (upgraded && tp.IsUpgradable)
                        CardCmd.Upgrade(tp, CardPreviewStyle.None);

                    await CardCmd.AutoPlay(ctx, tp, null);
                }
                catch (Exception e)
                {
                    Log.Error($"[BigSleepTheory] delayed ToiletPaper failed: {e}");
                }

                try
                {
                    var ftw = combat.CreateCard<ForgotToWater>(player);
                    await CardPileCmd.AddGeneratedCardToCombat(ftw, PileType.Hand, player);
                }
                catch (Exception e)
                {
                    Log.Error($"[BigSleepTheory] add ForgotToWater failed: {e}");
                }
            }
        }

        if (PendingUpgraded.Count == 0)
            await PowerCmd.Remove(this);
    }
}

/// <summary>表观遗传：本回合内所有收获的牌首次打出耗能变为 0。</summary>
public sealed class EpigeneticsPower : CultivatePowerBase
{
    public override Task OnHarvested(PlayerChoiceContext ctx, Player player, CardModel card)
    {
        if (player == Owner.Player && !card.EnergyCost.CostsX)
            card.EnergyCost.SetUntilPlayed(0, reduceOnly: true);

        return Task.CompletedTask;
    }

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && participants.Contains(Owner))
            await PowerCmd.Remove(this);
    }
}
