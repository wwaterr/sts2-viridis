using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Cultivate;
using Viridis.Pools;

namespace Viridis.Relics;

/// <summary>
/// 园艺工具（欧洛巴斯之触升级）：每个回合开始时，额外抽 1 张牌，然后栽培 1 张手牌。
/// </summary>
[RegisterRelic(typeof(ViridisRelicPool))]
public sealed class FusionGardeningToolsUpgraded : RelicModel
{
    // A later gold reward must not wrap a balance filled by Coin Stream.
    public override decimal ModifyGoldGained(Player player, decimal amount)
        => player == Owner ? Viridis.Powers.FusionCoinStreamPower.GoldWithinRange(player, amount) : amount;

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [CultivateTips.Cultivate, CultivateTips.Harvest];

    public override LocString Title => new("relics", "VIRIDIS_RELIC_FUSION_GARDENING_TOOLS_UPGRADED.title");

    public override RelicRarity Rarity => RelicRarity.Starter;

    private const string IconArt = "res://Viridis/B/images/relics/gardening_tools";
    public override string PackedIconPath => IconArt + ".ctex";
    protected override string PackedIconOutlinePath => IconArt + "_outline.ctex";
    protected override string BigIconPath => IconArt + "_big.ctex";

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext choiceContext, Player player)
    {
        try
        {
            if (player != Owner || player.Creature.CombatState is null)
                return;

            await CardPileCmd.Draw(choiceContext, 1m, player);
            Log.Info("[Cultivate] Upgraded Gardening Tools: turn start, drew 1, prompting cultivate");

            await CultivateSystem.CultivateFromHand(choiceContext, player, this);
        }
        catch (Exception e)
        {
            // 回合开始钩子里不能抛异常，否则整个战斗循环会死锁
            Log.Error($"[Cultivate] Upgraded Gardening Tools failed: {e}");
        }
    }
}
