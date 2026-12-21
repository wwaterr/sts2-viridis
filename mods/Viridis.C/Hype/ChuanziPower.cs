using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Hype;

/// <summary>串子：回合开始时随机获得 X 次 1 点活力或 1 点拉伸。</summary>
public sealed class FusionChuanziPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_CHUANZI_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_CHUANZI_POWER.description");

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/B/images/powers/chuanzi.ctex", "res://Viridis/B/images/powers/chuanzi.ctex");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        for (int i = 0; i < Amount; i++)
        {
            if (player.RunState.Rng.Niche.NextBool())
                await PowerCmd.Apply<VigorPower>(choiceContext, player.Creature, 1m, player.Creature, null);
            else
                await PowerCmd.Apply<StretchPower>(choiceContext, player.Creature, 1m, player.Creature, null);
        }
    }
}
