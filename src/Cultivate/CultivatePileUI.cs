using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace Viridis.Cultivate;

/// <summary>
/// Thin compatibility adapter for the cultivation queue UI. The visual queue
/// (growing previews and ready cards) is owned by <see cref="ReadyHandUI"/>.
/// </summary>
public static class CultivatePileUI
{
    private static Player? _player;

    public static void Attach(NCombatUi combatUi, Player player)
    {
        try
        {
            _player = player;
            ReadyHandUI.Attach(combatUi, player);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] CultivatePileUI.Attach failed: {e}");
        }
    }

    public static void Refresh(Player? player)
    {
        // 只有 Activate 可绑定本地玩家，远端栽培和战斗结束后的回调不能重新创建队列。
        if (_player is null || (player is not null && !ReferenceEquals(player, _player)))
            return;

        try
        {
            ReadyHandUI.Refresh(player ?? _player);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] CultivatePileUI.Refresh failed: {e}");
        }
    }

    public static void MarkPendingPlay(Planting planting) => ReadyHandUI.MarkPendingPlay(planting);

    public static void ReleasePendingPlay(Planting planting) => ReadyHandUI.ReleasePendingPlay(planting);

    public static void CancelActivePlay() => ReadyHandUI.CancelActivePlay();

    public static void Reset()
    {
        try
        {
            ReadyHandUI.Reset();
        }
        catch
        {
            // UI may already be freed
        }
        finally
        {
            _player = null;
        }
    }
}
