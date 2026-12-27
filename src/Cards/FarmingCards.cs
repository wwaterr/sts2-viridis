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
        if (IsUpgraded)
            await CultivateSystem.Grow(ctx, play.Player, 1);
        await Apply<FusionFarmerFormPower>(ctx, play, play.Player.Creature, 1m);
    }

    protected override void OnUpgrade()
    {
    }
}

/// <summary>养术高超：1费-罕见-攻击。造成6点伤害。枯萎1以使本牌在本局游戏中的基础伤害提高【2】（3）点（若选择先古牌则提高【4】（5）点）。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionCultivationMastery")]
public sealed class CultivationMastery : CultivateCard
{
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
        new DamageVar(6m, ValueProp.Move),
        new IntVar("Gain", 2m),
        new IntVar("AncientGain", 4m),
    };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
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
            BuffFromPlay(delta);
            if (DeckVersion is CultivationMastery deckCopy && !ReferenceEquals(deckCopy, this))
                deckCopy.BuffFromPlay(delta);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars["Gain"].UpgradeValueBy(1m);
        DynamicVars["AncientGain"].UpgradeValueBy(1m);
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        UpdateDamage();
    }

    private void BuffFromPlay(int extraDamage)
    {
        IncreasedDamage += extraDamage;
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
        new DamageVar(16m, ValueProp.Move),
        new IntVar("Multiplier", 3m),
    };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int kaoziStacks = HypeSystem.KaoziStacks(play.Player);

        if (CombatState is { } combat && combat.HittableEnemies.Count > 0)
        {
            var targets = combat.HittableEnemies.ToList();
            var results = new List<DamageResult>();
            await using var attack = await AttackContext.CreateAsync(combat, ctx, play);
            await CreatureCmd.TriggerAnim(play.Player.Creature, "Attack", play.Player.Character.AttackAnimDelay);
            foreach (var enemy in targets)
            {
                var noAttackIntent = enemy.Monster?.IntendsToAttack != true;
                var damage = DynamicVars.Damage.BaseValue + (noAttackIntent ? kaoziStacks * DynamicVars["Multiplier"].BaseValue : 0m);
                results.AddRange(await CreatureCmd.Damage(ctx, enemy, damage, DamageProps.card, this, play));

                if (noAttackIntent && enemy.IsAlive)
                    await CreatureCmd.Stun(enemy);
            }
            attack.AddHit(results);
        }

        if (play.Player.Creature.GetPower<FusionKaoziPower>() is { Amount: > 0 } kaozi)
            await HypeSystem.LoseKaozi(ctx, play.Player, kaozi.Amount);
        HypeSystem.RefreshPolarityDependents(play.Player);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(5m);
        DynamicVars["Multiplier"].UpgradeValueBy(1m);
    }
}
