using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Cultivate;
using Viridis.Hype;
using Viridis.Pools;

namespace Viridis.Cards;

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLikeYou")]
public sealed class LikeYou : PlaceholderArtCard, IHypeCard
{
    public LikeYou() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<FusionKaoziPower>(1m)];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<Joy>(IsUpgraded),
        HoverTipFactory.FromPower<FusionKaoziPower>(),
        HoverTipFactory.FromKeyword(ViewerCountKeyword.Value),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var state = play.Player.Creature.CombatState!;
        var joys = new List<CardModel>();
        for (var i = 0; i < 2; i++)
        {
            var joy = state.CreateCard<Joy>(play.Player);
            if (IsUpgraded)
                CardCmd.Upgrade(joy, CardPreviewStyle.None);
            joys.Add(joy);
        }
        await CardPileCmd.AddGeneratedCardsToCombat(joys, PileType.Hand, play.Player);
        await Apply<FusionLikeYouPower>(ctx, play, play.Player.Creature, DynamicVars["FusionKaoziPower"].BaseValue);
        HypeCardPreview.RefreshNow(play.Player);
    }
}

public sealed class FusionLikeYouPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_LIKE_YOU_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_LIKE_YOU_POWER.description");
    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/like_you.ctex", "res://Viridis/images/powers/like_you.ctex");

    public override async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Player == Owner.Player && play.Card is Joy)
            await HypeSystem.GainKaozi(ctx, play.Player, Amount, play.Card);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionHateYou")]
public sealed class HateYou : PlaceholderArtCard, IHypeCard
{
    public HateYou() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(8m, ValueProp.Move),
        new PowerVar<VulnerablePower>(2m),
        new PowerVar<DebilitatePower>(2m),
        new KaoziGainVar(3m),
    ];

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => IsUpgraded
        ?
        [
            HoverTipFactory.FromPower<VulnerablePower>(),
            HoverTipFactory.FromPower<DebilitatePower>(),
            HoverTipFactory.FromPower<FusionKaoziPower>(),
        ]
        :
        [
            HoverTipFactory.FromPower<VulnerablePower>(),
            HoverTipFactory.FromPower<FusionKaoziPower>(),
        ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (ResolveEnemy(play) is { } target)
        {
            await Hit(ctx, play, target, DynamicVars.Damage.BaseValue);
            await Apply<VulnerablePower>(ctx, play, target, DynamicVars["VulnerablePower"].BaseValue);
            if (IsUpgraded)
                await Apply<DebilitatePower>(ctx, play, target, DynamicVars["DebilitatePower"].BaseValue);
        }
        await HypeSystem.GainKaozi(ctx, play.Player, (int)DynamicVars["FusionKaoziPower"].BaseValue, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(1m);
        DynamicVars["FusionKaoziPower"].UpgradeValueBy(1m);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionEssentialFlirting")]
public sealed class EssentialFlirting : PlaceholderArtCard, IHypeCard
{
    public EssentialFlirting() : base(0, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionKaoziPower>(),
        HoverTipFactory.FromPower<FusionAntiStompPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (IsUpgraded)
        {
            var anti = play.Player.Creature.GetPower<FusionAntiStompPower>();
            if (anti is { Amount: > 0 })
            {
                var amount = anti.Amount;
                await HypeSystem.LoseAntiStomp(ctx, play.Player, amount);
                await HypeSystem.GainKaozi(ctx, play.Player, amount, this);
            }
        }

        await Apply<FusionEssentialFlirtingPower>(ctx, play, play.Player.Creature, 1m);
        HypeCardPreview.RefreshNow(play.Player);
    }
}

public sealed class FusionEssentialFlirtingPower : ModPowerTemplate
{
    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/essential_flirting.ctex", "res://Viridis/images/powers/essential_flirting.ctex");

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_ESSENTIAL_FLIRTING_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_ESSENTIAL_FLIRTING_POWER.description");

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext ctx, PowerModel power, decimal amount,
        Creature? applier, CardModel? cardSource)
    {
        if (HypeSystem.IsMutatingPolarity || power is not FusionAntiStompPower || power.Owner != Owner || amount <= 0m)
            return;

        var current = power.Amount;
        var converted = Math.Min((int)amount, current);
        if (converted <= 0)
            return;

        if (Owner.Player is { } owner)
            await HypeSystem.LoseAntiStomp(ctx, owner, converted);
        else if (current - converted <= 0)
            await PowerCmd.Remove(power);
        else
            power.SetAmount(current - converted);

        if (Owner.Player is { } player)
            await HypeSystem.GainKaozi(ctx, player, converted, cardSource);
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMountainClimbing")]
public sealed class MountainClimbing : PlaceholderArtCard, IHypeCard
{
    public MountainClimbing() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<IntangiblePower>(1m),
        new AntiStompGainIntVar(5m),
    ];

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Ethereal, CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<IntangiblePower>(),
        HoverTipFactory.FromPower<FusionAntiStompPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Apply<IntangiblePower>(ctx, play, play.Player.Creature, DynamicVars["IntangiblePower"].BaseValue);
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["AntiStomp"].BaseValue, this);
        PlayerCmd.EndTurn(play.Player, canBackOut: false);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionStreetTreeStream")]
public sealed class StreetTreeStream : PlaceholderArtCard, IHypeCard
{
    public StreetTreeStream() : base(3, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    public override CardAssetProfile AssetProfile =>
        new(PortraitPath: CultivateCard.PortraitFor(GetType()));

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(10m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromKeyword(ViewerCountKeyword.Value),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var damage = HypeSystem.GetAmount(play.Player) + DynamicVars.Damage.BaseValue;
        var hits = 1 + CountAncientCards(play.Player);
        if (ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, damage, hits);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(5m);

    private static int CountAncientCards(Player player)
    {
        var count = 0;
        if (player.PlayerCombatState is { } combat)
        {
            foreach (var pile in new[] { combat.Hand, combat.DrawPile, combat.DiscardPile })
            foreach (var card in pile.Cards)
                if (card.Rarity == CardRarity.Ancient && card.Pool is ViridisCardPool)
                    count++;
        }

        var cultivate = player.Creature.GetPower<FusionCultivateFieldPower>();
        if (cultivate is not null)
        {
            foreach (var planting in cultivate.Pending)
            {
                var card = planting.IsReady && planting.ReadyCard is not null
                    ? planting.ReadyCard
                    : ModelDb.GetByIdOrNull<CardModel>(planting.SourceId);
                if (card is not null && card.Rarity == CardRarity.Ancient && card.Pool is ViridisCardPool)
                    count++;
            }
        }

        return count;
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionVtuberAppreciationStream")]
public sealed class VtuberAppreciationStream : PlaceholderArtCard, IHypeCard
{
    public VtuberAppreciationStream() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(8m, ValueProp.Move),
        new PowerVar<WeakPower>(2m),
        new AntiStompGainVar(2m),
    ];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<WeakPower>(),
        HoverTipFactory.FromPower<FusionAntiStompPower>(),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, HypeSystem.GetAmount(play.Player) + DynamicVars.Block.BaseValue);
        await Apply<WeakPower>(ctx, play, play.Player.Creature, DynamicVars["WeakPower"].BaseValue);
        await HypeSystem.GainAntiStomp(ctx, play.Player, (int)DynamicVars["FusionAntiStompPower"].BaseValue, this);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(5m);
}


public sealed class FusionDormantSlg : PlaceholderArtCard, IHypeCard
{
    public FusionDormantSlg() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(7m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var target = play.Target!;
        await CreatureCmd.GainBlock(target, IsUpgraded ? 10m : 7m, BlockProps.card, play);
        await Block(ctx, play, target.Block * 2m);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMoeRadioStream")]
public sealed class MoeRadioStream : PlaceholderArtCard, IHypeCard
{
    public MoeRadioStream() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new KaoziGainVar(3m),
        new IntVar("Viewer", 3m),
    ];

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromPower<FusionKaoziPower>(),
        HoverTipFactory.FromKeyword(ViewerCountKeyword.Value),
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await HypeSystem.GainKaozi(ctx, play.Player, (int)DynamicVars["FusionKaoziPower"].BaseValue, this);
        HypeSystem.Add(play.Player, (int)DynamicVars["Viewer"].BaseValue);

        var enemies = CombatState?.HittableEnemies?.ToList();
        if (enemies is null || enemies.Count == 0)
            return;

        // Randomly divide all stacks between (enemy, debuff) pairs. At most
        // three applications per enemy, even after many Viewer doublings.
        int total = HypeSystem.GetAmount(play.Player);
        if (total <= 0)
            return;
        var cuts = new int[enemies.Count * 3 + 1];
        cuts[^1] = total;
        for (int i = 1; i < cuts.Length - 1; i++)
            cuts[i] = play.Player.RunState.Rng.Niche.NextInt(total + 1);
        Array.Sort(cuts);
        for (int i = 0; i < cuts.Length - 1; i++)
        {
            int amount = cuts[i + 1] - cuts[i];
            if (amount == 0)
                continue;
            var target = enemies[i / 3];
            switch (i % 3)
            {
                case 0:
                    await Apply<FrailPower>(ctx, play, target, amount);
                    break;
                case 1:
                    await Apply<WeakPower>(ctx, play, target, amount);
                    break;
                default:
                    await Apply<VulnerablePower>(ctx, play, target, amount);
                    break;
            }
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars["FusionKaoziPower"].UpgradeValueBy(1m);
        DynamicVars["Viewer"].UpgradeValueBy(1m);
    }
}
