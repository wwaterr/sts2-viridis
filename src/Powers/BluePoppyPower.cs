using System.Diagnostics;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Cards;

namespace Viridis.Powers;

public sealed class FusionBluePoppyPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_BLUE_POPPY_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_BLUE_POPPY_POWER.description");
    public override PowerAssetProfile AssetProfile =>
        new(ModelDb.Power<UnmovablePower>().PackedIconPath, ModelDb.Power<UnmovablePower>().ResolvedBigIconPath);

    private sealed class Data
    {
        public readonly HashSet<CardPlay> Doubled = new(ReferenceEqualityComparer.Instance);
        public readonly List<CardPlay> Active = new();
    }

    protected override object InitInternalData() => new Data();

    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == CombatSide.Player && participants.Contains(Owner))
        {
            var data = GetInternalData<Data>();
            data.Doubled.Clear();
            data.Active.Clear();
        }
        return Task.CompletedTask;
    }

    // 同一次出牌的多个结算共用一个名额，重放有独立的 CardPlay。预览只查询，不消耗。
    private bool Eligible(CardPlay? play)
    {
        var used = GetInternalData<Data>().Doubled;
        return used.Count < Amount || (play != null && used.Contains(play));
    }

    private void Record(CardPlay play)
    {
        if (GetInternalData<Data>().Doubled.Add(play))
            Flash();
    }

    public override decimal ModifyBlockMultiplicative(Creature target, decimal block, ValueProp props,
        CardModel? cardSource, CardPlay? cardPlay)
    {
        if (target != Owner || !props.IsCardOrMonsterMove() || cardSource?.Owner != Owner.Player)
            return 1m;
        return Eligible(cardPlay) ? 2m : 1m;
    }

    public override Task AfterModifyingBlockAmount(decimal modifiedAmount, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (modifiedAmount > 0 && cardPlay != null && cardPlay.Player == Owner.Player)
            Record(cardPlay);
        return Task.CompletedTask;
    }

    internal decimal CardEnergy(CardPlay play, decimal amount)
    {
        if (amount <= 0 || play.Player != Owner.Player || !Eligible(play)
            || Owner.GetPower<NoEnergyGainPower>() != null)
            return amount;
        Record(play);
        return 2m * amount;
    }

    // 原版 GainEnergy 不携带 CardPlay。仅对其它牌（如喜悦）跟踪当前出牌；
    // 小松绿牌显式传递来源，防止把叶脉、遗物和回合回能算进去。
    public override Task BeforeCardPlayed(CardPlay play)
    {
        if (play.Player == Owner.Player)
            GetInternalData<Data>().Active.Add(play);
        return Task.CompletedTask;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        GetInternalData<Data>().Active.Remove(play);
        return Task.CompletedTask;
    }

    public override decimal ModifyEnergyGain(Player player, decimal amount)
    {
        if (player != Owner.Player || amount <= 0)
            return amount;
        var active = GetInternalData<Data>().Active;
        if (active.Count == 0 || active[^1].Card is CultivateCard || !Eligible(active[^1]))
            return amount;

        var play = active[^1];
        // 只认直接发放能量的卡牌模型。异步 OnPlay 的 MoveNext 位于该模型的嵌套类型。
        foreach (var frame in new StackTrace(false).GetFrames())
        {
            for (var type = frame.GetMethod()?.DeclaringType; type != null; type = type.DeclaringType)
            {
                if (type == typeof(FusionBluePoppyPower) || !typeof(AbstractModel).IsAssignableFrom(type))
                    continue;
                return type.IsInstanceOfType(play.Card) && typeof(CardModel).IsAssignableFrom(type)
                    ? CardEnergy(play, amount) : amount;
            }
        }
        return amount;
    }
}
