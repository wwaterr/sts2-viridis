using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;
using STS2RitsuLib.Scaffolding.Content.Patches;
using Viridis.Hype;
using Viridis.Powers;

namespace Viridis.Cultivate;

/// <summary>栽培相关能力的基类：提供"栽培 / 收获 / 清库"三个事件钩子。</summary>
public abstract class CultivatePowerBase : ModPowerTemplate
{
    public override LocString Title => new("powers", $"VIRIDIS_POWER_{Id.Entry}.title");

    public override LocString Description => new("powers", $"VIRIDIS_POWER_{Id.Entry}.description");

    public override PowerAssetProfile AssetProfile =>
        new(ViridisPowerIcons.For(GetType().Name), ViridisPowerIcons.For(GetType().Name));

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    protected static int Pile(Player player) => CultivateSystem.PileCount(player);

    public virtual Task OnCultivated(PlayerChoiceContext ctx, Player player, CardModel plantedCard) => Task.CompletedTask;

    public virtual Task OnHarvested(PlayerChoiceContext ctx, Player player, CardModel card) => Task.CompletedTask;

    public virtual Task OnPileCleared(PlayerChoiceContext ctx, Player player, int count) => Task.CompletedTask;

    public virtual Task OnWithered(PlayerChoiceContext ctx, Player player, Planting planting) => Task.CompletedTask;

    protected async Task Block(Player player, decimal amount)
        => await CreatureCmd.GainBlock(player.Creature, amount, ValueProp.Unpowered, null);

    protected async Task Draw(PlayerChoiceContext ctx, Player player, int count)
        => await CardPileCmd.Draw(ctx, count, player);
}

/// <summary>本回合力量（回合结束时移除）。</summary>
public sealed class FusionTempStrengthPower : TemporaryStrengthPower, IModPowerAssetOverrides
{
    public override AbstractModel OriginModel => ModelDb.Card<Viridis.Cards.FriedEgg>();
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_TEMP_STRENGTH_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_TEMP_STRENGTH_POWER.description");
    public string CustomIconPath => InternallyAppliedPower.PackedIconPath;
    public string CustomBigIconPath => InternallyAppliedPower.ResolvedBigIconPath;
    public PowerAssetProfile AssetProfile => new(CustomIconPath, CustomBigIconPath);
}

/// <summary>本回合敏捷（回合结束时移除）。</summary>
public sealed class FusionTempDexterityPower : TemporaryDexterityPower, IModPowerAssetOverrides
{
    public override AbstractModel OriginModel => ModelDb.Card<Viridis.Cards.Weasel>();
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_TEMP_DEXTERITY_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_TEMP_DEXTERITY_POWER.description");
    public string CustomIconPath => InternallyAppliedPower.PackedIconPath;
    public string CustomBigIconPath => InternallyAppliedPower.ResolvedBigIconPath;
    public PowerAssetProfile AssetProfile => new(CustomIconPath, CustomBigIconPath);
}

/// <summary>共生：每次栽培成功后，对一个随机敌人造成等同于层数的伤害。</summary>
public sealed class FusionSymbiosisPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player, CardModel plantedCard)
    {
        if (Owner != player.Creature || Owner.CombatState?.HittableEnemies is not { Count: > 0 } enemies)
            return;

        var target = player.RunState.Rng.CombatTargets.NextItem(enemies);
        if (target is null)
            return;

        Flash();
        await CreatureCmd.Damage(ctx, target, Amount, ValueProp.Unpowered, Owner);
    }
}

/// <summary>根系网络：自己的回合结束时，栽培区每有1张牌便获得等同层数的格挡（先于回合结束自动收获结算）。</summary>
public sealed class FusionRootNetworkPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner))
            return;

        var player = Owner.Player;
        if (player is null)
            return;

        int n = Pile(player);
        for (int i = 0; i < n; i++)
            await Block(player, Amount);
    }
}

/// <summary>千年古树：自己的回合开始时，获得每株 1 点格挡、升级额外格挡与 1 点能量。</summary>
public sealed class FusionAncientTreePower : CultivatePowerBase
{
    public decimal BonusBlock { get; set; }

    public override LocString Description
    {
        get
        {
            var description = new LocString("powers", "VIRIDIS_POWER_FUSION_ANCIENT_TREE_POWER.description");
            description.Add("HasBonusBlock", BonusBlock > 0m);
            description.Add("BonusBlock", BonusBlock);
            return description;
        }
    }

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext ctx, Player player)
    {
        if (Owner.Player != player)
            return;

        decimal block = Pile(player) + BonusBlock;
        if (block > 0m)
            await Block(player, block);

        await PlayerCmd.GainEnergy(1m, player);
    }
}

/// <summary>冠层：回合开始时按栽培区牌数与本次收获数获得能量。</summary>
public sealed class FusionCanopyPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    private int _harvested;

    public override Task OnHarvested(PlayerChoiceContext ctx, Player player, CardModel card)
    {
        if (player == Owner.Player)
            _harvested++;
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        int n = Pile(player) + _harvested;
        _harvested = 0;

        if (n > 0)
            await PlayerCmd.GainEnergy(n * Amount, player);
    }
}

/// <summary>母株：回合开始时若栽培牌库为空，栽培 2 张手牌。</summary>
public sealed class FusionMotherPlantPower : CultivatePowerBase
{
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player || Pile(player) > 0)
            return;

        await CultivateSystem.CultivateFromHand(ctx, player, this);
        await CultivateSystem.CultivateFromHand(ctx, player, this);
    }
}

/// <summary>苔原：自己的回合开始时获得等同层数的格挡。</summary>
public sealed class FusionTundraPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player.Creature == Owner)
            await CreatureCmd.GainBlock(Owner, Amount, ValueProp.Unpowered, null);
    }
}

/// <summary>再来一盆：每当你栽培 1 张牌，抽等同层数的牌。</summary>
public sealed class FusionMycorrhizaPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player, CardModel plantedCard)
        => await Draw(ctx, player, Amount);
}

/// <summary>年轮刻印：每张主收获品产生一次格挡。</summary>
public sealed class FusionTreeRingMarkPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;


    public override async Task OnHarvested(PlayerChoiceContext ctx, Player player, CardModel card)
        => await Block(player, Amount);
}

/// <summary>叶脉：每当你打出一张先古牌，获得 1 点能量。</summary>
public sealed class FusionLeafVeinPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner == Owner.Player && cardPlay.Card.Rarity == CardRarity.Ancient)
            await PlayerCmd.GainEnergy(Amount, Owner.Player);
    }
}

/// <summary>丰饶：每当你收获 1 张牌，随机获得 1 点力量或 1 点敏捷；升级后的每一层改为两者都获得。</summary>
public sealed class FusionForestLordPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    /// <summary>其中有多少层来自升级后的丰饶。</summary>
    public int BothStacks { get; set; }

    public override async Task OnHarvested(PlayerChoiceContext ctx, Player player, CardModel card)
    {
        if (player != Owner.Player)
            return;

        int stacks = Math.Max(0, Amount);
        if (stacks == 0)
            return;

        Flash();
        int both = Math.Clamp(BothStacks, 0, stacks);
        for (int i = 0; i < stacks; i++)
        {
            if (i < both)
            {
                await PowerCmd.Apply<StrengthPower>(ctx, player.Creature, 1m, player.Creature, null);
                await PowerCmd.Apply<DexterityPower>(ctx, player.Creature, 1m, player.Creature, null);
                continue;
            }

            if (player.RunState.Rng.Niche.NextBool())
                await PowerCmd.Apply<StrengthPower>(ctx, player.Creature, 1m, player.Creature, null);
            else
                await PowerCmd.Apply<DexterityPower>(ctx, player.Creature, 1m, player.Creature, null);
        }
    }
}

/// <summary>深根：每当你栽培 1 张牌，获得 1 点力量与 1 点敏捷。</summary>
public sealed class FusionDeepRootPower : CultivatePowerBase
{
    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player, CardModel plantedCard)
    {
        await PowerCmd.Apply<StrengthPower>(ctx, player.Creature, 1m, player.Creature, null);
        await PowerCmd.Apply<DexterityPower>(ctx, player.Creature, 1m, player.Creature, null);
    }
}

/// <summary>花芽分化：回合开始时，按栽培区牌数及累计收获数随机造成伤害。</summary>
public sealed class FusionFlowerBudPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        // Harvest moves a card out of Pending. Count successful deliveries once,
        // including those from before this power was played. Withering adds none.
        var field = Owner.GetPower<FusionCultivateFieldPower>();
        if (field is null)
            return;

        int hits = field.Pending.Count + field.HarvestCount;
        if (hits > 0)
            Flash();
        for (int i = 0; i < hits; i++)
        {
            // Resolve the targets again after each hit in case one died.
            var enemies = Owner.CombatState?.HittableEnemies;
            if (enemies is null || enemies.Count == 0 || Owner.IsDead)
                break;
            var target = player.RunState.Rng.CombatTargets.NextItem(enemies);
            if (target is null)
                break;
            await CreatureCmd.Damage(ctx, target, Amount, ValueProp.Unpowered, Owner);
        }
    }
}

/// <summary>树液：本回合无法栽培（回合结束时移除）。</summary>
public sealed class FusionNoCultivatePower : CultivatePowerBase
{
    public override async Task BeforeSideTurnEnd(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
            await PowerCmd.Remove(this);
    }
}

/// <summary>老树盘根：你的下一次栽培剩余回合为 1（消耗）。</summary>
public sealed class FusionNextCultivateFastPower : CultivatePowerBase
{
}

/// <summary>纪录片回：下一次栽培时获得 1 点能量并抽 1 张牌。</summary>
public sealed class FusionNextCultivateEnergyPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player, CardModel plantedCard)
    {
        int stacks = Amount;
        await PowerCmd.Remove(this);
        await PlayerCmd.GainEnergy(stacks, player);
        await Draw(ctx, player, stacks);
    }
}

/// <summary>顽强：按被栽培牌的不可被打出关键词选择敏捷或覆甲。</summary>
public sealed class FusionLandedRootPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task OnCultivated(PlayerChoiceContext ctx, Player player, CardModel plantedCard)
    {
        if (plantedCard.Keywords.Contains(CardKeyword.Unplayable))
            await PowerCmd.Apply<DexterityPower>(ctx, Owner, Amount, Owner, null);
        else
            await PowerCmd.Apply<PlatingPower>(ctx, Owner, Amount, Owner, null);
    }
}

/// <summary>泥炭：回合结束时若栽培牌库非空，抽 1 张牌（然后移除）。</summary>
public sealed class FusionDelayedDrawPower : CultivatePowerBase
{
    public override async Task BeforeSideTurnEnd(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner))
            return;

        var player = Owner.Player;
        if (player is not null && Pile(player) > 0)
            await Draw(ctx, player, 1);

        await PowerCmd.Remove(this);
    }
}

/// <summary>幼苗移栽：回合结束时生长 1（然后移除）。</summary>
public sealed class FusionDelayedGrowPower : CultivatePowerBase
{
    public override async Task BeforeSideTurnEnd(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner))
            return;

        var player = Owner.Player;
        if (player is not null)
            await CultivateSystem.Grow(ctx, player, 1);

        await PowerCmd.Remove(this);
    }
}

/// <summary>年轮循环：每两次自己的回合开始，生长 3。</summary>
public sealed class FusionSpringCyclePower : CultivatePowerBase
{
    private int _turns;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (Owner.Player != player)
            return;

        _turns++;
        if (_turns % 2 != 0)
            return;

        await CultivateSystem.Grow(ctx, player, 3);
    }
}

/// <summary>世界树：回合开始时栽培 1 张手牌；每次收获额外获得 1 张同稀有度牌。</summary>
public sealed class FusionWorldTreePower : CultivatePowerBase
{
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player == Owner.Player)
            await CultivateSystem.CultivateFromHand(ctx, player, this);
    }
}

/// <summary>始祖孢子：栽培牌库被清空时，对所有敌人造成 20 点伤害。</summary>
public sealed class FusionPrimordialSporePower : CultivatePowerBase
{
    public override async Task OnPileCleared(PlayerChoiceContext ctx, Player player, int count)
    {
        var enemies = player.Creature.CombatState?.HittableEnemies;
        if (enemies is null)
            return;

        foreach (var e in enemies.ToList())
        {
            try
            {
                await CreatureCmd.Damage(ctx, e, 20m, ValueProp.Unpowered, Owner);
            }
            catch (Exception ex)
            {
                Log.Error($"[Cultivate] primordial spore damage failed: {ex.Message}");
            }
        }
    }
}

/// <summary>腐殖循环：每当你收获 1 张牌，将其复制加入手牌。</summary>
public sealed class FusionHumusCyclePower : CultivatePowerBase
{
}

/// <summary>落叶层：下个回合开始时获得格挡并生长 1。</summary>
public sealed class FusionLeafLitterPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;
    private List<decimal> Payments => GetInternalData<List<decimal>>();
    protected override object InitInternalData() => new List<decimal>();
    public decimal BlockValue { set => Payments.Add(value); }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner.Player)
            return;

        var payments = Payments.ToArray();
        await PowerCmd.Remove(this);
        foreach (var block in payments)
        {
            await Block(player, block);
            await CultivateSystem.Grow(ctx, player, 1);
        }
    }
}

/// <summary>老树盘根：回合结束时获得格挡；受到未被格挡的伤害时移除。</summary>
public sealed class FusionOldTreeRootsPower : CultivatePowerBase
{
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task AfterSideTurnEnd(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
            await Block(Owner.Player!, Amount);
    }

    public override async Task AfterDamageReceived(PlayerChoiceContext ctx, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (target == Owner && result.UnblockedDamage > 0m)
            await PowerCmd.Remove(this);
    }
}

public static class CultivateFlags
{
    public static bool CanCultivate(Player player)
        => player.Creature?.GetPower<FusionNoCultivatePower>() is null;

    public static bool NextCultivateFast(Player player)
        => player.Creature?.GetPower<FusionNextCultivateFastPower>() is not null;

    public static bool Has<T>(Player player) where T : PowerModel
        => player.Creature?.GetPower<T>() is not null;
}
