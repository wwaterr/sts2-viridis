using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;
using MegaCrit.Sts2.Core.HoverTips;

namespace Viridis.Cards;

// ---------- 普通牌（第二组） ----------

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionVineWhip")]
public sealed class VineWhip : CultivateCard, IHypeCard
{
    public VineWhip() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromKeyword(AntiStompKeyword.Value),
        HoverTipFactory.FromPower<VulnerablePower>(),
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<FusionAntiStompPower>(2m),
        new DamageVar(4m, ValueProp.Move),
        new PowerVar<VulnerablePower>(2m),
    ];

    protected override void OnUpgrade()
    {
        DynamicVars["FusionAntiStompPower"].UpgradeValueBy(1m);
        DynamicVars.Damage.UpgradeValueBy(3m);
    }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["FusionAntiStompPower"].BaseValue, this);
        if (play.Player.Creature.IsAlive)
            await CreatureCmd.Damage(ctx, play.Player.Creature, 2m, ValueProp.Unpowered, null, play);

        if (play.Player.Creature.IsAlive && ResolveEnemy(play) is { } target)
        {
            await Hit(ctx, play, target, DynamicVars.Damage.BaseValue);
            await Apply<VulnerablePower>(ctx, play, target, DynamicVars["VulnerablePower"].BaseValue);
        }
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionPhotosynthesis")]
public sealed class Photosynthesis : CultivateCard
{
    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [CultivateTips.Cultivate];

    public Photosynthesis() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new EnergyVar(1), new CardsVar(1)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int times = 1 + Pile(play);
        for (int i = 0; i < times; i++)
        {
            await Energy(ctx, play, DynamicVars.Energy.IntValue);
            await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, play.Player);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSporePowder")]
public sealed class SporePowder : CultivateCard
{
    public SporePowder() : base(1, CardType.Attack, CardRarity.Common, TargetType.AllEnemies) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(8m, ValueProp.Move)];

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(4m);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await HitAll(ctx, play, DynamicVars.Damage.BaseValue);
        await CultivateSystem.CultivateFromHand(ctx, play.Player, this);
    }
}

public sealed class FusionDormantBark : CultivateCard
{
    public FusionDormantBark() : base(3, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(25m, ValueProp.Move)];

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(5m);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => await Block(ctx, play, DynamicVars.Block.BaseValue);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionCutting")]
public sealed class Cutting : CultivateCard
{
    public Cutting() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new CardsVar(3)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, play.Player);
        await CultivateSystem.CultivateFromHand(ctx, play.Player, this);
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

public sealed class FusionDormantDew : CultivateCard
{
    public FusionDormantDew() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(3m, ValueProp.Move)];

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(2m);

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        await CardPileCmd.Draw(ctx, 1m, play.Player);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionResin")]
public sealed class Resin : CultivateCard
{
    public Resin() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(6m, ValueProp.Move), new CardsVar(1)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        var drawn = await CardPileCmd.Draw(ctx, DynamicVars.Cards.BaseValue, play.Player);
        foreach (var card in drawn)
            card.AddKeyword(CardKeyword.Retain);
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionBud")]
public sealed class Bud : CultivateCard
{
    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [CultivateTips.Cultivate, ..base.CardSpecificHoverTips];

    public Bud() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override bool ShowsCultivateKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new EnergyVar(1)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Energy(ctx, play, DynamicVars.Energy.IntValue);
        await CultivateSystem.CultivateFromHand(ctx, play.Player, this);
    }

    protected override void OnUpgrade() => RemoveKeyword(CardKeyword.Exhaust);
}


public sealed class FusionDormantLeafReturn : CultivateCard
{
    public FusionDormantLeafReturn() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { ViewerCountKeyword.Value };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var pile = play.Player.PlayerCombatState?.DiscardPile;
        if (pile is null || pile.Cards.Count == 0)
            return;

        int count = Math.Min(pile.Cards.Count, 1 + HypeSystem.GetAmount(play.Player) / 4);
        var prefs = new MegaCrit.Sts2.Core.CardSelection.CardSelectorPrefs(
            new MegaCrit.Sts2.Core.Localization.LocString("cards", "HOLOGRAM.selectionScreenPrompt"), count)
        {
            Cancelable = true,
            RequireManualConfirmation = false
        };

        var selected = await CardSelectCmd.FromCombatPile(ctx, pile, play.Player, prefs);
        if (selected is null)
            return;

        foreach (var card in selected)
            await CardPileCmd.Add(card, PileType.Hand);
    }

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}
