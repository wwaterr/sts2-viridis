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

[RegisterCard(typeof(ViridisCardPool))]
public sealed class FarmerForm : CultivateCard
{
    public FarmerForm()
        : base(3, CardType.Power, CardRarity.Rare, TargetType.Self)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(GrowKeyword.Value);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        CultivateTips.Cultivate,
        CultivateTips.Harvest
    ];

    public override CardAssetProfile AssetProfile =>
        new(PortraitPath: $"{ModEntry.ResPath}/images/cards/farmer_form_card.ctex");

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<FarmerFormPower>(ctx, play, play.Player.Creature, 1m);
    }

    protected override void OnUpgrade()
    {
        AddKeyword(CardKeyword.Innate);
    }
}

[RegisterCard(typeof(ViridisCardPool))]
public sealed class ScaleInsect : CultivateCard
{
    public ScaleInsect()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(10m, ValueProp.Move),
        new PowerVar<VulnerablePower>(2m)
    };

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromKeyword(WitherKeyword.Value),
        CultivateTips.Cultivate
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (await CultivateSystem.Wither(ctx, play.Player) && play.Target is not null)
            await Apply<VulnerablePower>(ctx, play, play.Target, DynamicVars["VulnerablePower"].BaseValue);

        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
        DynamicVars["VulnerablePower"].UpgradeValueBy(1m);
    }
}

/// <summary>养术高超：1费-罕见-攻击。造成6点伤害。枯萎1以使本牌在本局游戏中的基础伤害提高【2】（3）点（若选择先古牌则提高【4】（5）点）。消耗。</summary>
[RegisterCard(typeof(ViridisCardPool))]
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
        new(PortraitPath: $"{ModEntry.ResPath}/images/cards/cultivation_mastery.ctex");

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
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
        if (play.Target is not null)
            await Hit(ctx, play, play.Target, DynamicVars.Damage.BaseValue);

        var withered = await CultivateSystem.WitherExactAndReturn(
            ctx,
            play.Player,
            1,
            "VIRIDIS_CARD_SELECT_CULTIVATE_PROMPT");
        if (withered.Count > 0)
        {
            bool anyAncient = withered.Any(p => p.SourceRarity == CardRarity.Ancient);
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

[RegisterCard(typeof(ViridisCardPool))]
public sealed class KaoziSlayer : CultivateCard, IHypeCard
{
    public KaoziSlayer()
        : base(2, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies)
    {
    }

    protected override bool IsPlayable => HypeSystem.IsInKaoziStance(Owner);

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Exhaust,
        KaoziKeyword.Value
    };

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromKeyword(KaoziStanceKeyword.Value),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(16m, ValueProp.Move)
    };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var beforeStance = HypeSystem.GetStance(play.Player);
        var kaozi = play.Player.Creature.GetPower<KaoziPower>();
        await PowerCmd.Remove(kaozi);
        HypeSystem.RefreshPolarityDependents(play.Player);
        await HypeSystem.NotifyIfStanceChanged(ctx, play.Player, beforeStance);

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
