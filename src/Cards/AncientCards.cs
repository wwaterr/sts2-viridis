using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using Viridis.Characters;
using Viridis.Config;
using Viridis.Cultivate;
using Viridis.Pools;
using MegaCrit.Sts2.Core.HoverTips;

namespace Viridis.Cards;

// ---------- 先古牌 ----------

/// <summary>打出或永久栽培触发后，仅升级本场战斗中的这张牌（基础 7 伤/格挡）。</summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSmallPine")]
public sealed class SmallPine : CultivateCard
{
    protected override IEnumerable<IHoverTip> CardSpecificHoverTips => [CultivateTips.Cultivate];

    public SmallPine() : base(1, CardType.Attack, CardRarity.Ancient, TargetType.RandomEnemy) { }

    public override bool GainsBlock => true;
    public override int MaxUpgradeLevel => 999_999_999; // 与暗淡匕首相同

    public override CardAssetProfile AssetProfile =>
        new(PortraitPath: CultivateCard.PortraitFor(GetType()));

    protected override bool ShowsCultivateKeyword => false;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        new[] { PermanentCultivateKeyword.Value };

    public override bool CultivatesPermanently => true;

    public override decimal PermanentBlockValue => DynamicVars.Block.BaseValue;

    public override decimal PermanentDamageValue => DynamicVars.Damage.BaseValue;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(7m, ValueProp.Move), new DamageVar(7m, ValueProp.Move)];

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) =>
        ResolveAndUpgrade(ctx, play.Player, play);

    internal async Task ResolveAndUpgrade(PlayerChoiceContext ctx, Player player, CardPlay? play)
    {
        await CreatureCmd.GainBlock(player.Creature, DynamicVars.Block.BaseValue, BlockProps.card, play);

        if (player.Creature.CombatState is { HittableEnemies.Count: > 0 } state)
        {
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                .FromCard(this, play)
                .TargetingRandomOpponents(state)
                .WithHitFx("vfx/vfx_attack_slash")
                .Execute(ctx);
        }

        CardCmd.Upgrade(this, CardPreviewStyle.None);
    }

    protected override void OnUpgrade()
    {
        decimal bonus = 3m + CurrentUpgradeLevel;
        DynamicVars.Block.UpgradeValueBy(bonus);
        DynamicVars.Damage.UpgradeValueBy(bonus);
    }
}

/// <summary>
/// 山绿篱：获得 5（6）点无实体和 99 层中毒。由尘封魔典作为小松绿的先古候选获得。
/// </summary>
[RegisterDustyTomeCard(typeof(ViridisCharacter))]
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMountainHedge")]
public sealed class MountainHedge : CultivateCard
{
    public MountainHedge() : base(4, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    internal const string SpecialPortrait = "res://Viridis/images/cards_special/mountain_hedge.ctex";
    internal static string CurrentPortrait => ViridisSettings.StreamerMode
        ? PortraitFor(typeof(MountainHedge))
        : SpecialPortrait;

    public override CardAssetProfile AssetProfile => new(PortraitPath: CurrentPortrait);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new DynamicVar[]
        {
            new PowerVar<IntangiblePower>(5m),
            new PowerVar<PoisonPower>(99m),
        };

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var player = play.Player;
        await CreatureCmd.TriggerAnim(player.Creature, "PowerUp", player.Character.PowerUpAnimDelay);
        await Apply<IntangiblePower>(ctx, play, player.Creature, DynamicVars["IntangiblePower"].BaseValue);
        await Apply<PoisonPower>(ctx, play, player.Creature, DynamicVars["PoisonPower"].BaseValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["IntangiblePower"].UpgradeValueBy(1m);
    }
}
