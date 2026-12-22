using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.InspectScreens;
using Viridis.Cultivate;
using Viridis.Relics;
using ViridisCombat;

namespace Viridis.Hype;

/// <summary>战斗建立时给所有需要的玩家挂上隐藏的同接计数器并清理栽培合批状态。</summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.SetUpCombat))]
public static class HypeCombatSetupPatch
{
    [HarmonyPostfix]
    public static void Postfix(CombatState state)
    {
        HypeSystem.ResetTurnTriggers();
        CultivateSystem.ResetHandCultivateBatches();
        foreach (var player in state.Players)
            if (CombatVariant.Owns(player))
                HypeSystem.Ensure(player);
    }
}

/// <summary>只为本地玩家所属的版本挂载面板。计数器只在 SetUpCombat 创建。</summary>
[HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.Activate))]
public static class HypeCombatUiPatch
{
    [HarmonyPostfix]
    public static void Postfix(NCombatUi __instance, CombatState state)
    {
        var me = LocalContext.GetMe(state);
        if (me is null)
            return;

        if (CombatVariant.Owns(me))
            HypeCounterUI.Attach(__instance, me);

        if (CombatVariant.Owns(me) || state.Players.Any(CombatVariant.Owns))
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
        PolarityBarUI.Reset();
        CultivatePileUI.CancelActivePlay();
        CultivatePileUI.Reset();
        CultivateSystem.ResetHandCultivateBatches();
    }
}

[HarmonyPatch(typeof(NCombatUi), "OnCombatEnded")]
public static class HypeCombatEndedResetPatch
{
    [HarmonyPrefix]
    public static void Prefix()
    {
        PolarityBarUI.Reset();
        CultivatePileUI.CancelActivePlay();
        CultivatePileUI.Reset();
    }
}

/// <summary>人物 HP 条正上方挂载并同步定位「反踩 (-10) ← 0 → 考子 (+10)」四区段滑条。</summary>
[HarmonyPatch(typeof(NCreatureStateDisplay))]
public static class PolarityBarDisplayPatch
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(NCreatureStateDisplay.SetCreature))]
    public static void AfterSetCreature(
        NCreatureStateDisplay __instance,
        NHealthBar ____healthBar,
        NPowerContainer ____powerContainer,
        Creature creature)
    {
        PolarityBarUI.Attach(__instance, ____healthBar, ____powerContainer, creature);
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(NCreatureStateDisplay.SetCreatureBounds))]
    public static void AfterSetCreatureBounds(
        NCreatureStateDisplay __instance,
        NHealthBar ____healthBar,
        NPowerContainer ____powerContainer)
    {
        PolarityBarUI.Reposition(__instance, ____healthBar, ____powerContainer);
    }

    [HarmonyPostfix]
    [HarmonyPatch("RefreshValues")]
    public static void AfterRefreshValues(
        NCreatureStateDisplay __instance,
        NHealthBar ____healthBar,
        NPowerContainer ____powerContainer,
        Creature? ____creature)
    {
        PolarityBarUI.Reposition(__instance, ____healthBar, ____powerContainer);
        if (____creature?.Player is { } player)
            PolarityBarUI.Refresh(player);
    }
}

/// <summary>当血条容器重新计算布局或宽度时，立即同步极性滑条的位置与尺寸。</summary>
[HarmonyPatch(typeof(NHealthBar))]
public static class PolarityBarHealthBarLayoutPatch
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(NHealthBar.UpdateLayoutForCreatureBounds))]
    public static void AfterUpdateLayout(NHealthBar __instance)
    {
        PolarityBarUI.RepositionForHealthBar(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch("SetHpBarContainerSizeWithOffsetsImmediately")]
    public static void AfterSetSizeImmediately(NHealthBar __instance)
    {
        PolarityBarUI.RepositionForHealthBar(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(NHealthBar.RefreshValues))]
    public static void AfterRefreshValues(NHealthBar __instance)
    {
        PolarityBarUI.RepositionForHealthBar(__instance);
    }
}

/// <summary>考子 / 反踩层数变化时实时刷新人物血条上方极性滑条。</summary>
[HarmonyPatch(typeof(NCreature))]
public static class PolarityBarCreaturePowerPatch
{
    [HarmonyPostfix]
    [HarmonyPatch("OnPowerApplied")]
    public static void AfterPowerApplied(NCreature __instance, PowerModel power)
    {
        if (power is FusionKaoziPower or FusionAntiStompPower && __instance.Entity?.Player is { } player)
            PolarityBarUI.Refresh(player);
    }

    [HarmonyPostfix]
    [HarmonyPatch("OnPowerIncreased")]
    public static void AfterPowerIncreased(NCreature __instance, PowerModel power)
    {
        if (power is FusionKaoziPower or FusionAntiStompPower && __instance.Entity?.Player is { } player)
            PolarityBarUI.Refresh(player);
    }

    [HarmonyPostfix]
    [HarmonyPatch("OnPowerRemoved")]
    public static void AfterPowerRemoved(NCreature __instance, PowerModel power)
    {
        if (power is FusionKaoziPower or FusionAntiStompPower && __instance.Entity?.Player is { } player)
            PolarityBarUI.Refresh(player);
    }
}

/// <summary>将考子/反踩层数与说明合入角色的 Buff 悬停提示，移入角色或血条区域即可一同显示。</summary>
[HarmonyPatch(typeof(Creature), nameof(Creature.HoverTips), MethodType.Getter)]
public static class CreaturePolarityHoverTipsPatch
{
    [HarmonyPostfix]
    public static void Postfix(Creature __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (!__instance.IsPlayer
            || __instance.Player is not { } player
            || !CombatVariant.Owns(player)
            || !PolarityBarUI.ShouldShow(player))
            return;

        var polarityTips = PolarityBarUI.BuildHoverTips(player);
        __result = __result is null ? polarityTips : polarityTips.Concat(__result);
    }
}

/// <summary>点开“园丁手套 / 园艺工具”遗物详情界面时，展示原版栽培详细长描述。</summary>
[HarmonyPatch(typeof(NInspectRelicScreen), "UpdateRelicDisplay")]
public static class GardeningToolsInspectTipPatch
{
    [HarmonyPostfix]
    public static void Postfix(
        IReadOnlyList<RelicModel>? ____relics,
        int ____index,
        Control? ____hoverTipRect)
    {
        if (____relics is null || ____index < 0 || ____index >= ____relics.Count)
            return;

        var relic = ____relics[____index];
        if (relic is not (FusionGardeningTools or FusionGardeningToolsUpgraded))
            return;

        if (____hoverTipRect is null || !GodotObject.IsInstanceValid(____hoverTipRect))
            return;

        NHoverTipSet.Remove(____hoverTipRect);
        var detailedCultivate = new HoverTip(
            new LocString("card_keywords", "VIRIDIS_KEYWORD_FUSION_CULTIVATE_DETAILED.title"),
            new LocString("card_keywords", "VIRIDIS_KEYWORD_FUSION_CULTIVATE_DETAILED.description"),
            null!);
        var tipSet = NHoverTipSet.CreateAndShow(
            ____hoverTipRect,
            new IHoverTip[] { detailedCultivate, CultivateTips.Harvest },
            HoverTipAlignment.Right);
        tipSet?.SetAlignment(____hoverTipRect, HoverTipAlignment.Right);
    }
}

/// <summary>每次悬浮提示中出现「栽培」描述时，自动紧随其后附带「收获」描述。</summary>
[HarmonyPatch(typeof(NHoverTipSet), "Init")]
public static class CultivateAlwaysWithHarvestTipPatch
{
    [HarmonyPrefix]
    public static void Prefix(ref IEnumerable<IHoverTip> hoverTips)
    {
        if (hoverTips is null)
            return;

        var list = hoverTips.ToList();
        if (list.Count == 0)
            return;

        string cultivateId = CultivateTips.Cultivate.Id;
        string harvestId = CultivateTips.Harvest.Id;

        if (list.Any(t => string.Equals(t.Id, harvestId, StringComparison.Ordinal)))
            return;

        int cultivateIdx = list.FindIndex(t =>
            string.Equals(t.Id, cultivateId, StringComparison.Ordinal)
            || (t.Id?.Contains("VIRIDIS_KEYWORD_FUSION_CULTIVATE", StringComparison.Ordinal) == true));

        if (cultivateIdx < 0)
            return;

        list.Insert(cultivateIdx + 1, CultivateTips.Harvest);
        hoverTips = list;
    }
}
