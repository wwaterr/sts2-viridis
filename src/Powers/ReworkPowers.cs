using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using Viridis.Characters;
using Viridis.Cultivate;
using Viridis.Hype;

namespace Viridis.Powers;

/// <summary>每层在首张收获后给能量，升级层在第二张收获后再给能量。</summary>
public sealed class FusionSmugVillagerPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;
    public int UpgradedStacks { get; set; }

    public override LocString Description
    {
        get
        {
            if (UpgradedStacks <= 0)
                return base.Description;
            var text = new LocString("powers", $"VIRIDIS_POWER_{Id.Entry}.upgradedDescription");
            text.Add("SecondEnergy", Math.Min(UpgradedStacks, Amount));
            return text;
        }
    }

    private int _lastHarvest = int.MinValue;
    private int _triggers;

    public override async Task OnHarvested(PlayerChoiceContext ctx, Player player, CardModel card)
    {
        if (player != Owner.Player || player.PlayerCombatState is not { } state)
            return;
        if (_lastHarvest != state.TurnNumber)
        {
            _lastHarvest = state.TurnNumber;
            _triggers = 0;
        }
        if (_triggers >= 2)
            return;

        // 在能量事件前占用次数，追加层数不重置本回合的收获序号。
        int energy = _triggers++ == 0 ? Amount : Math.Min(UpgradedStacks, Amount);
        if (energy <= 0)
            return;
        Flash();
        await PlayerCmd.GainEnergy(energy, player);
    }
}

/// <summary>纪录片已报备：3费罕见技能。立即和下两回合开始时获得16（20）点格挡，加入红sc。</summary>
public sealed class FusionDocumentaryFiledPower : CultivatePowerBase
{
    public sealed class Entry
    {
        public int TurnsLeft;
        public decimal Block;
    }

    public List<Entry> Entries => GetInternalData<List<Entry>>();

    protected override object InitInternalData() => new List<Entry>();

    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Description
    {
        get
        {
            var desc = new LocString("powers", "VIRIDIS_POWER_FUSION_DOCUMENTARY_FILED_POWER.description");
            decimal nextBlock = Entries.Where(e => e.TurnsLeft > 0).Sum(e => e.Block);
            desc.Add("NextBlock", nextBlock);
            return desc;
        }
    }

    public void AddSchedule(int turns, decimal block)
    {
        if (turns <= 0 || block <= 0m)
            return;

        Entries.Add(new Entry { TurnsLeft = turns, Block = block });
        SetAmount(Entries.Max(e => e.TurnsLeft));
        Flash();
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        decimal totalBlock = Entries.Where(e => e.TurnsLeft > 0).Sum(e => e.Block);
        if (totalBlock > 0m)
        {
            Flash();
            await Block(player, totalBlock);
        }

        foreach (var entry in Entries)
            entry.TurnsLeft--;

        Entries.RemoveAll(e => e.TurnsLeft <= 0);
        if (Entries.Count == 0)
            await PowerCmd.Remove(this);
        else
            SetAmount(Entries.Max(e => e.TurnsLeft));
    }
}

/// <summary>绿友会：下一回合开始时，所有其他玩家获得你收获的牌的复制品。</summary>
public sealed class FusionGreenFriendsPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public int TargetTurn { get; set; }

    public override async Task OnHarvested(PlayerChoiceContext ctx, Player player, CardModel card)
    {
        if (player != Owner.Player)
            return;

        int currentTurn = player.PlayerCombatState?.TurnNumber ?? -1;
        if (currentTurn != TargetTurn)
            return;

        var combat = player.Creature.CombatState;
        if (combat is null)
            return;

        var canonical = ModelDb.GetByIdOrNull<CardModel>(card.Id);
        if (canonical is null)
            return;

        var others = combat.Players.Where(p => p != player && p.Creature.IsAlive).ToList();
        if (others.Count == 0)
            return;

        Flash();
        foreach (var other in others)
        {
            for (int i = 0; i < Amount; i++)
            {
                var copy = combat.CreateCard(canonical, other);
                if (card.IsUpgraded && copy.IsUpgradable)
                    CardCmd.Upgrade(copy, CardPreviewStyle.None);

                var otherHand = other.PlayerCombatState?.Hand;
                var dest = otherHand is not null && otherHand.Cards.Count < CardPile.MaxCardsInHand
                    ? PileType.Hand
                    : PileType.Discard;

                await CardPileCmd.AddGeneratedCardToCombat(copy, dest, other);
            }
        }
    }

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        int currentTurn = player.PlayerCombatState?.TurnNumber ?? -1;
        if (currentTurn >= TargetTurn)
            await PowerCmd.Remove(this);
    }
}

/// <summary>隐藏辅助能力：下个回合开始时将记录的牌返回手牌（用于「无穷无尽的卫！」）。</summary>
public sealed class FusionReturnCardNextTurnPower : PowerModel
{
    public List<CardModel> Cards => GetInternalData<List<CardModel>>();

    protected override object InitInternalData() => new List<CardModel>();

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    protected override bool IsVisibleInternal => false;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        var toReturn = Cards.ToList();
        Cards.Clear();

        var hand = player.PlayerCombatState?.Hand;
        foreach (var card in toReturn)
        {
            if (hand is null || hand.Cards.Count >= CardPile.MaxCardsInHand)
                break;

            if (card.Owner == player && card.Pile is { Type: PileType.Draw or PileType.Discard })
                await CardPileCmd.Add(card, PileType.Hand);
        }

        if (Cards.Count == 0)
            await PowerCmd.Remove(this);
    }
}
