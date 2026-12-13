using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Viridis.Cultivate;

namespace Viridis.Hype;

/// <summary>战斗建立时给所有需要的玩家挂上隐藏的同接计数器。</summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.SetUpCombat))]
public static class HypeCombatSetupPatch
{
    [HarmonyPostfix]
    public static void Postfix(CombatState state)
    {
        foreach (var player in state.Players)
            HypeSystem.Ensure(player);
    }
}

/// <summary>本地玩家战斗 UI 建立后创建同接面板；这里再兜底一次计数器。</summary>
[HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.Activate))]
public static class HypeCombatUiPatch
{
    [HarmonyPostfix]
    public static void Postfix(NCombatUi __instance, CombatState state)
    {
        var me = LocalContext.GetMe(state);
        if (me is null)
            return;

        HypeSystem.Ensure(me);
        HypeCounterUI.Attach(__instance, me);
        // B 版抽屉式栽培区 UI：战斗 UI 建立后挂载，随战斗 UI 生命周期销毁。
        CultivatePileUI.Attach(__instance, me);
    }
}

[HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.Deactivate))]
public static class HypeCombatUiResetPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        HypeCounterUI.Reset();
        CultivatePileUI.Reset();
    }
}

/// <summary>战斗结束后奖励/死亡界面出现前立刻隐藏栽培区 UI。</summary>
[HarmonyPatch(typeof(NCombatUi), "OnCombatEnded")]
public static class HypeCombatEndedResetPatch
{
    [HarmonyPrefix]
    public static void Prefix()
    {
        CultivatePileUI.Reset();
    }
}
