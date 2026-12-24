using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace Viridis.Cultivate;

/// <summary>保留栽培系统和出牌同步共用的入口，由双排手牌管理全部战斗界面状态。</summary>
public static class CultivatePileUI
{
    public static void Attach(NCombatUi combatUi, Player player) => ReadyHandUI.Attach(combatUi, player);

    public static void Refresh(Player? player) => ReadyHandUI.Refresh(player);

    public static void MarkPendingPlay(Planting planting) => ReadyHandUI.MarkPendingPlay(planting);

    public static void ReleasePendingPlay(Planting planting) => ReadyHandUI.ReleasePendingPlay(planting);

    public static void CancelActivePlay() => ReadyHandUI.CancelActivePlay();

    public static void Reset() => ReadyHandUI.Reset();
}
