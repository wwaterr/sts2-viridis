using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMulberry")]
public sealed class Mulberry : AncientPlaceholderArtCard
{
    public Mulberry() : base(2, CardType.Skill, CardRarity.Ancient, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<VulnerablePower>(2m),
        new PowerVar<FusionMangoPower>(45m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await ApplyAll<VulnerablePower>(ctx, play, DynamicVars["VulnerablePower"].BaseValue);
        await Apply<FusionMangoPower>(ctx, play, play.Player.Creature, DynamicVars["FusionMangoPower"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["VulnerablePower"].UpgradeValueBy(1m);
        DynamicVars["FusionMangoPower"].UpgradeValueBy(10m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMabaoer")]
public sealed class Mabaoer : AncientPlaceholderArtCard
{
    public Mabaoer() : base(3, CardType.Skill, CardRarity.Ancient, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var creature = play.Player.Creature;
        var beforeStance = HypeSystem.GetStance(play.Player);
        var total = 0;

        if (creature.GetPower<FusionKaoziPower>() is { } kaozi)
        {
            total += kaozi.Amount;
            await PowerCmd.Remove(kaozi);
        }

        if (creature.GetPower<PoisonPower>() is { } poison)
        {
            total += poison.Amount;
            await PowerCmd.Remove(poison);
        }

        if (IsUpgraded && creature.GetPower<FusionAntiStompPower>() is { } antiStomp)
        {
            total += antiStomp.Amount;
            await PowerCmd.Remove(antiStomp);
        }

        HypeSystem.RefreshPolarityDependents(play.Player);
        await HypeSystem.NotifyIfStanceChanged(ctx, play.Player, beforeStance);

        if (total > 0)
            await Apply<RegenPower>(ctx, play, creature, total);

        await Apply<ExtraTurnPower>(ctx, play, creature, 1m);
        PlayerCmd.EndTurn(play.Player, canBackOut: false);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionYew")]
public sealed class Yew : AncientPlaceholderArtCard
{
    public Yew() : base(2, CardType.Skill, CardRarity.Ancient, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(GymnospermKeyword.Value);

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(16m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        var owner = play.Player.Creature;
        var power = await PowerCmd.Apply<FusionYewPower>(ctx, owner, 1m, owner, this);
        power?.AddCopy();
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBrackenFern")]
public sealed class BrackenFern : AncientPlaceholderArtCard
{
    public BrackenFern() : base(0, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(GymnospermKeyword.Value);

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(6m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var zeroCostPlayed = CombatManager.Instance.History.CardPlaysFinished.Count(
            e => e.CardPlay.Player == play.Player
                 && e.CardPlay.Card.EnergyCost.Canonical == 0);
        if (ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, DynamicVars.Damage.BaseValue, 1 + zeroCostPlayed);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLongLeafFern")]
public sealed class LongLeafFern : AncientPlaceholderArtCard
{
    public LongLeafFern() : base(0, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        base.CanonicalKeywords.Append(GymnospermKeyword.Value);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(12m),
        new ExtraDamageVar(1m),
        new CalculatedDamageVar(ValueProp.Move)
            .WithMultiplier((card, _) => card.Owner.Creature.GetPower<FusionLongLeafFernPower>()?.Amount ?? 0),
        new PowerVar<FusionLongLeafFernPower>(3m),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await HitCalculatedEnemy(ctx, play);
        await Apply<FusionLongLeafFernPower>(ctx, play, play.Player.Creature, DynamicVars["FusionLongLeafFernPower"].BaseValue);

        var combat = play.Player.Creature.CombatState;
        if (combat is null)
            return;

        var discardCopy = combat.CreateCard<LongLeafFern>(play.Player);
        var drawCopy = combat.CreateCard<LongLeafFern>(play.Player);
        if (IsUpgraded)
        {
            CardCmd.Upgrade(discardCopy, CardPreviewStyle.None);
            CardCmd.Upgrade(drawCopy, CardPreviewStyle.None);
        }

        await CardPileCmd.AddGeneratedCardToCombat(discardCopy, PileType.Discard, play.Player);
        await CardPileCmd.AddGeneratedCardToCombat(drawCopy, PileType.Draw, play.Player);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(4m);
        DynamicVars["FusionLongLeafFernPower"].UpgradeValueBy(2m);
    }
}
