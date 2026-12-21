using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary;
using MegaCrit.Sts2.Core.Nodes.Screens.PotionLab;
using MegaCrit.Sts2.Core.Nodes.Screens.RelicCollection;
using MegaCrit.Sts2.Core.Saves;
using Viridis.Config;
using ViridisCombat;

namespace Viridis.Patches;

/// <summary>
/// B 版的「全遇见」只影响本程序集的卡牌、遗物及药水，避免覆盖主版调试开关。
/// </summary>
[HarmonyPatch(typeof(NCardLibraryGrid))]
public static class CompendiumCardLibraryAllSeenPatch
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(NCardLibraryGrid.RefreshVisibility))]
    public static void AfterRefreshVisibility(
        List<CardModel>? ____allCards,
        HashSet<ModelId>? ____seenCards)
    {
        if (!ViridisSettings.CompendiumAllSeen || ____seenCards is null)
            return;

        foreach (var card in ModelDb.AllCards.Where(CombatVariant.OwnsModel))
            ____seenCards.Add(card.Id);
    }

    [HarmonyPostfix]
    [HarmonyPatch("GetCardVisibility")]
    public static void AfterGetCardVisibility(CardModel card, ref ModelVisibility __result)
    {
        if (!CombatVariant.OwnsModel(card) || !ViridisSettings.CompendiumAllSeen)
            return;

        if (__result == ModelVisibility.NotSeen)
            __result = ModelVisibility.Visible;
    }
}

/// <summary>
/// NCardLibrary.ShowCardDetail 会直接检查 SaveManager.Instance.Progress.DiscoveredCards
/// 并据此过滤放大检视列表，导致尚未在真实存档中遇见的牌在卡牌库里点击无反应。
/// 开启「百科全遇见」时直接基于当前网格可见卡牌打开 NInspectCardScreen，不改写存档。
/// </summary>
[HarmonyPatch(typeof(NCardLibrary), "ShowCardDetail")]
public static class CompendiumCardLibraryShowDetailPatch
{
    [HarmonyPrefix]
    public static bool Prefix(
        NCardHolder holder,
        NCardLibraryGrid? ____grid,
        NLibraryStatTickbox? ____viewUpgrades,
        ref Control? ____lastHoveredControl)
    {
        if (holder.CardModel is not { } card || !CombatVariant.OwnsModel(card) || !ViridisSettings.CompendiumAllSeen)
            return true;

        if (____grid is null)
            return false;

        ____lastHoveredControl = holder;
        List<CardModel> visible = ____grid.VisibleCards.ToList();
        int idx = visible.IndexOf(holder.CardModel);
        if (idx < 0)
        {
            visible.Add(holder.CardModel);
            idx = visible.Count - 1;
        }

        NGame.Instance?.GetInspectCardScreen()?.Open(visible, idx, ____viewUpgrades?.IsTicked ?? false);
        return false;
    }
}

[HarmonyPatch(typeof(NRelicCollectionCategory), nameof(NRelicCollectionCategory.LoadRelics))]
public static class CompendiumRelicCategoryAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(
        HashSet<RelicModel>? seenRelics,
        HashSet<RelicModel>? allUnlockedRelics)
    {
        if (!ViridisSettings.CompendiumAllSeen || seenRelics is null)
            return;

        if (allUnlockedRelics is not null)
            seenRelics.UnionWith(allUnlockedRelics.Where(CombatVariant.OwnsModel));
    }
}

[HarmonyPatch(typeof(NRelicCollectionEntry), nameof(NRelicCollectionEntry.Create))]
public static class CompendiumRelicEntryAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(RelicModel relic, ref ModelVisibility visibility)
    {
        if (!CombatVariant.OwnsModel(relic) || !ViridisSettings.CompendiumAllSeen)
            return;

        if (visibility == ModelVisibility.NotSeen)
            visibility = ModelVisibility.Visible;
    }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.IsRelicSeen))]
public static class CompendiumRelicInspectSeenPatch
{
    [HarmonyPostfix]
    public static void Postfix(RelicModel relic, ref bool __result)
    {
        if (CombatVariant.OwnsModel(relic) && ViridisSettings.CompendiumAllSeen)
            __result = true;
    }
}

[HarmonyPatch(typeof(NPotionLabCategory), nameof(NPotionLabCategory.LoadPotions))]
public static class CompendiumPotionCategoryAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(
        HashSet<PotionModel>? seenPotions,
        HashSet<PotionModel>? allUnlockedPotions)
    {
        if (!ViridisSettings.CompendiumAllSeen || seenPotions is null)
            return;

        if (allUnlockedPotions is not null)
            seenPotions.UnionWith(allUnlockedPotions.Where(CombatVariant.OwnsModel));
    }
}

[HarmonyPatch(typeof(NLabPotionHolder), nameof(NLabPotionHolder.Create))]
public static class CompendiumPotionHolderAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(PotionModel potion, ref ModelVisibility visibility)
    {
        if (!CombatVariant.OwnsModel(potion) || !ViridisSettings.CompendiumAllSeen)
            return;

        if (visibility == ModelVisibility.NotSeen)
            visibility = ModelVisibility.Visible;
    }
}
