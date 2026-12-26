using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.RunData;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;

namespace Viridis.Cards;

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionFarmerForm")]
public sealed class FarmerForm : CultivateCard
{
    public FarmerForm()
        : base(3, CardType.Power, CardRarity.Rare, TargetType.Self)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(GrowKeyword.Value);

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        CultivateTips.Cultivate,
        CultivateTips.Harvest
    ];

    public override CardAssetProfile AssetProfile =>
        new(PortraitPath: CultivateCard.PortraitFor(GetType()));

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<FusionFarmerFormPower>(ctx, play, play.Player.Creature, 1m);
    }

    protected override void OnUpgrade()
    {
        AddKeyword(CardKeyword.Innate);
    }
}

/// <summary>养术高超：每次成功枯萎后，本局该玩家的所有同名牌共享基础伤害加成。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionCultivationMastery")]
public sealed class CultivationMastery : CultivateCard
{
    internal sealed class Progress
    {
        public int Bonus { get; set; }
    }

    private static PlayerRunSavedData<Progress>? _progress;
    internal static void RegisterProgress() =>
        _progress ??= RunSavedDataStore.For(ModEntry.ModId).RegisterPerPlayer("cultivation_mastery", () => new Progress());

    private const int BaseDamageValue = 6;
    private int _currentDamage = BaseDamageValue;
    private int _increasedDamage;

    public CultivationMastery()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
    }

    public override CardAssetProfile AssetProfile =>
        new(PortraitPath: CultivateCard.PortraitFor(GetType()));

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromKeyword(WitherKeyword.Value),
        CultivateTips.WitherXTo,
        CultivateTips.Cultivate
    ];

    [SavedProperty]
    public int CurrentDamage
    {
        get => _currentDamage;
        set
        {
            AssertMutable();
            _currentDamage = value;
            DynamicVars.Damage.BaseValue = _currentDamage;
        }
    }

    [SavedProperty]
    public int IncreasedDamage
    {
        get => _increasedDamage;
        set
        {
            AssertMutable();
            _increasedDamage = value;
        }
    }

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(BaseDamageValue, ValueProp.Move),
        new IntVar("Gain", 4m),
        new IntVar("AncientGain", 10m),
    };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        SyncDamage(play.Player);
        if (ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, DynamicVars.Damage.BaseValue);

        var withered = await CultivateSystem.WitherExactAndReturn(
            ctx,
            play.Player,
            1,
            "VIRIDIS_CARD_FUSION_SELECT_CULTIVATE_PROMPT");
        if (withered.Count > 0)
        {
            bool anyAncient = withered.Any(p =>
                (p.IsReady && p.ReadyCard is not null ? p.ReadyCard.Rarity : p.SourceRarity) == CardRarity.Ancient);
            int delta = (int)(anyAncient ? DynamicVars["AncientGain"].BaseValue : DynamicVars["Gain"].BaseValue);
            IncreaseAll(play.Player, delta);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars["Gain"].UpgradeValueBy(2m);
        DynamicVars["AncientGain"].UpgradeValueBy(5m);
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        UpdateDamage();
    }

    private int SharedBonus(Player player)
    {
        // Old saves store independent bonuses. Cloning a card must not double the bonus.
        int bonus = 0;
        if (player.RunState is RunState run && _progress != null
            && _progress.TryGet(run, player.NetId, out var progress))
            bonus = progress.Bonus;
        foreach (var card in player.Deck.Cards.OfType<CultivationMastery>())
            bonus = Math.Max(bonus, card.IncreasedDamage);
        return bonus;
    }

    internal void SyncDamage(Player player)
    {
        int bonus = SharedBonus(player);
        if (bonus > IncreasedDamage)
            SetBonus(bonus);
    }

    private void IncreaseAll(Player player, int delta)
    {
        int bonus = (int)Math.Min(int.MaxValue - BaseDamageValue,
            (long)Math.Max(SharedBonus(player), IncreasedDamage) + delta);
        if (player.RunState is RunState)
            _progress?.Modify(player, data => data.Bonus = bonus);

        // Assign the same total even if a card is referenced by multiple collections.
        SetBonus(bonus);
        foreach (var card in player.Piles.SelectMany(pile => pile.Cards).OfType<CultivationMastery>())
            card.SetBonus(bonus);
        if (player.Creature.GetPower<FusionCultivateFieldPower>() is { } field)
            foreach (var planting in field.Pending)
                if (planting.ReadyCard is CultivationMastery ready)
                    ready.SetBonus(bonus);
    }

    private void SetBonus(int bonus)
    {
        if (IncreasedDamage == bonus) return;
        IncreasedDamage = bonus;
        UpdateDamage();
    }

    private void UpdateDamage()
    {
        CurrentDamage = BaseDamageValue + IncreasedDamage;
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionKaoziSlayer")]
public sealed class KaoziSlayer : CultivateCard, IHypeCard
{
    public KaoziSlayer()
        : base(2, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Exhaust,
        KaoziKeyword.Value
    };

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(16m, ValueProp.Move)
    };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var kaozi = play.Player.Creature.GetPower<FusionKaoziPower>();
        await PowerCmd.Remove(kaozi);
        HypeSystem.RefreshPolarityDependents(play.Player);

        if (CombatState is not { } combat || combat.HittableEnemies.Count == 0)
            return;

        var targets = combat.HittableEnemies.ToList();
        var results = new List<DamageResult>();
        await using var attack = await AttackContext.CreateAsync(combat, ctx, play);
        await CreatureCmd.TriggerAnim(play.Player.Creature, "Attack", play.Player.Character.AttackAnimDelay);
        foreach (var enemy in targets)
        {
            var triggersKaoziBonus = enemy.Monster?.IntendsToAttack != true;
            var damage = DynamicVars.Damage.BaseValue * (triggersKaoziBonus ? 3m : 1m);
            results.AddRange(await CreatureCmd.Damage(ctx, enemy, damage, DamageProps.card, this, play));

            if (triggersKaoziBonus && enemy.IsAlive)
                await CreatureCmd.Stun(enemy);
        }
        attack.AddHit(results);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(5m);
    }
}
