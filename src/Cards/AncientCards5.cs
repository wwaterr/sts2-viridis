using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLondonPlane")]
public sealed class LondonPlane : AncientPlaceholderArtCard
{
    public LondonPlane() : base(2, CardType.Skill, CardRarity.Ancient, TargetType.Self) { }

    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(10m, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.ReplayStatic)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Block(ctx, play, DynamicVars.Block.BaseValue);
        var player = play.Player;
        var cards = player.PlayerCombatState?.AllCards ?? [];
        var pending = player.Creature.GetPower<FusionCultivateFieldPower>()?.Pending;
        if (pending is not null)
            cards = cards.Concat(pending.Where(p => p.IsReady).Select(p => p.ReadyCard).OfType<CardModel>());

        // 出牌区和额外手牌可能已在 AllCards 中，同一实例只加一次。重放次数在打出前已锁定。
        foreach (var card in cards.Append(this).Distinct<CardModel>(ReferenceEqualityComparer.Instance).ToList())
            if ((IsUpgraded && ReferenceEquals(card, this)) || card.Rarity is CardRarity.Basic or CardRarity.Common)
                card.BaseReplayCount++;
    }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMahonia")]
public sealed class Mahonia : AncientPlaceholderArtCard
{
    public Mahonia() : base(1, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<FusionMahoniaPower>(2m)];
    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        [HoverTipFactory.FromPower<StrengthPower>(), HoverTipFactory.FromPower<DexterityPower>()];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play) =>
        await Apply<FusionMahoniaPower>(ctx, play, play.Player.Creature, DynamicVars["FusionMahoniaPower"].BaseValue);

    protected override void OnUpgrade() => DynamicVars["FusionMahoniaPower"].UpgradeValueBy(1m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionLittleGirlRose")]
public sealed class LittleGirlRose : AncientPlaceholderArtCard
{
    public LittleGirlRose() : base(0, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    protected override bool HasEnergyCostX => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(10m, ValueProp.Move)];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        int x = ResolveEnergyXValue();
        if (x <= 0)
            return;
        if (ResolveEnemy(play) is { } target)
            await Hit(ctx, play, target, DynamicVars.Damage.BaseValue, x);
        await Energy(ctx, play, x);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionAlpineRhododendron")]
public sealed class AlpineRhododendron : AncientPlaceholderArtCard
{
    public AlpineRhododendron() : base(0, CardType.Attack, CardRarity.Ancient, TargetType.AllEnemies) { }

    protected override bool HasEnergyCostX => true;

    // 与原版单次扣血上限一致。先限制阶乘，再限制易伤等修正后的数值，避免转 int 溢出。
    private const int DamageLimit = 999_999_999;

    internal static int FactorialDamage(int x)
    {
        if (x >= 13)
            return DamageLimit;
        int damage = 1;
        for (int i = 2; i <= x; i++)
            damage *= i;
        return damage;
    }

    public override decimal ModifyDamageCap(Creature? target, ValueProp props, Creature? dealer,
        CardModel? cardSource, CardPlay? cardPlay) =>
        cardSource == this ? DamageLimit : decimal.MaxValue;

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play) =>
        await HitAll(ctx, play, FactorialDamage(ResolveEnergyXValue()));

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}
