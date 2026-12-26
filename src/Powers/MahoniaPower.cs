using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Powers;

public sealed class FusionMahoniaPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_MAHONIA_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_MAHONIA_POWER.description");
    public override PowerAssetProfile AssetProfile =>
        new("res://images/relics/new_leaf.png", "res://images/relics/new_leaf.png");

    private sealed class Data
    {
        public CardPlayFinishedEntry? LastTrigger;
    }

    protected override object InitInternalData() => new Data();

    public override async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Player != Owner.Player || Owner.CombatState is not { } state)
            return;
        var data = GetInternalData<Data>();
        if (data.LastTrigger?.HappenedThisTurn(state) == true)
            return;

        // 结算记录包括十大功劳本身及获取能力前打出的牌。只统计本人的本回合。
        var types = new HashSet<CardType>();
        CardPlayFinishedEntry? last = null;
        foreach (var entry in CombatManager.Instance.History.CardPlaysFinished)
        {
            if (entry.CardPlay.Player != play.Player || !entry.HappenedThisTurn(state))
                continue;
            types.Add(entry.CardPlay.Card.Type);
            last = entry;
        }
        if (!types.Contains(CardType.Attack) || !types.Contains(CardType.Skill) || !types.Contains(CardType.Power))
            return;

        data.LastTrigger = last;
        int gain = Amount;
        foreach (var debuff in Owner.Powers.Where(p => p.Type == PowerType.Debuff).ToList())
            await PowerCmd.Remove(debuff);
        await PowerCmd.Apply<StrengthPower>(ctx, Owner, gain, Owner, play.Card);
        await PowerCmd.Apply<DexterityPower>(ctx, Owner, gain, Owner, play.Card);
    }
}
