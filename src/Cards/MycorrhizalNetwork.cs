using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Pools;

namespace Viridis.Cards;

// FusionMycorrhiza 是已发布的「再来一盆」，保留其原始标识与存档兼容性。
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionMycorrhizalNetwork")]
public sealed class MycorrhizalNetwork : CultivateCard
{
    public MycorrhizalNetwork() : base(3, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
        [CultivateTips.Cultivate, CultivateTips.Harvest];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new PowerVar<FusionMycorrhizalNetworkPower>(2m)];

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) =>
        Apply<FusionMycorrhizalNetworkPower>(ctx, play, play.Player.Creature,
            DynamicVars["FusionMycorrhizalNetworkPower"].BaseValue);

    protected override void OnUpgrade() =>
        DynamicVars["FusionMycorrhizalNetworkPower"].UpgradeValueBy(1m);
}
