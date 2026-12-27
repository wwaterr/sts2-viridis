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
using Viridis.Config;
using Viridis.Cultivate;
using Viridis.Jirousu;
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

        PunchButton.Attach(__instance, state, me);
    }
}

[HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.Deactivate))]
public static class HypeCombatUiResetPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        HypeCounterUI.Reset();
        PunchButton.Reset();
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
        PunchButton.Reset();
        CultivatePileUI.CancelActivePlay();
        CultivatePileUI.Reset();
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
            ViridisKeywordIcons.Load(ViridisKeywordIcons.Cultivate));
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

        if (!ViridisSettings.IsFullHypeMode)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var id = list[i].Id;
                if (id is null)
                    continue;
                string? kw = null;
                string? iconPath = null;
                if (id.Contains("FUSION_KAOZI", StringComparison.OrdinalIgnoreCase))
                {
                    kw = "KAOZI";
                    iconPath = ViridisKeywordIcons.Kaozi;
                }
                else if (id.Contains("FUSION_ANTI_STOMP", StringComparison.OrdinalIgnoreCase))
                {
                    kw = "ANTI_STOMP";
                    iconPath = ViridisKeywordIcons.AntiStomp;
                }
                if (kw is not null && iconPath is not null)
                {
                    list[i] = new HoverTip(
                        new LocString("card_keywords", $"VIRIDIS_KEYWORD_FUSION_{kw}.title"),
                        new LocString("card_keywords", $"VIRIDIS_KEYWORD_FUSION_{kw}.simpleDescription"),
                        ViridisKeywordIcons.Load(iconPath));
                }
            }
            hoverTips = list;
        }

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

/// <summary>手牌布局刷新时同步每张手牌顶部中央的考子/反踩极性收益图标。</summary>
[HarmonyPatch(typeof(NPlayerHand), "RefreshLayout")]
public static class HypeHandPolarityBadgePatch
{
    [HarmonyPostfix]
    public static void Postfix(NPlayerHand __instance)
    {
        HypeCardPreview.SyncHandBadges(__instance);
    }
}
