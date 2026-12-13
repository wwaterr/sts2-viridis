using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.Bestiary;
using MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary;
using MegaCrit.Sts2.Core.Nodes.Screens.PotionLab;
using MegaCrit.Sts2.Core.Nodes.Screens.RelicCollection;
using MegaCrit.Sts2.Core.Saves;
using Viridis.Config;

namespace Viridis.Patches;

/// <summary>
/// 百科大全默认全遇见状态：在不改写玩家真实存档进度的前提下，
/// 将卡牌库、遗物图鉴、药水实验室与怪物图鉴的未遇见条目统一按已遇见（Visible）展示。
/// 可在模组设置中随时开关（默认开启）。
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

        if (____allCards is not null)
        {
            foreach (var card in ____allCards)
                ____seenCards.Add(card.Id);
        }

        foreach (var card in ModelDb.AllCards)
            ____seenCards.Add(card.Id);
    }

    [HarmonyPostfix]
    [HarmonyPatch("GetCardVisibility")]
    public static void AfterGetCardVisibility(ref ModelVisibility __result)
    {
        if (!ViridisSettings.CompendiumAllSeen)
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
        if (!ViridisSettings.CompendiumAllSeen)
            return true;

        if (holder.CardModel is null || ____grid is null)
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
            seenRelics.UnionWith(allUnlockedRelics);
    }
}

[HarmonyPatch(typeof(NRelicCollectionEntry), nameof(NRelicCollectionEntry.Create))]
public static class CompendiumRelicEntryAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(ref ModelVisibility visibility)
    {
        if (!ViridisSettings.CompendiumAllSeen)
            return;

        if (visibility == ModelVisibility.NotSeen)
            visibility = ModelVisibility.Visible;
    }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.IsRelicSeen))]
public static class CompendiumRelicInspectSeenPatch
{
    [HarmonyPostfix]
    public static void Postfix(ref bool __result)
    {
        if (ViridisSettings.CompendiumAllSeen)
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
            seenPotions.UnionWith(allUnlockedPotions);
    }
}

[HarmonyPatch(typeof(NLabPotionHolder), nameof(NLabPotionHolder.Create))]
public static class CompendiumPotionHolderAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(ref ModelVisibility visibility)
    {
        if (!ViridisSettings.CompendiumAllSeen)
            return;

        if (visibility == ModelVisibility.NotSeen)
            visibility = ModelVisibility.Visible;
    }
}

[HarmonyPatch(typeof(NBestiary), "CreateEntries")]
public static class CompendiumBestiaryAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(
        HashSet<ModelId>? ____discoveredMonsterIds,
        HashSet<ModelId>? ____discoveredEncounterIds)
    {
        if (!ViridisSettings.CompendiumAllSeen)
            return;

        if (____discoveredMonsterIds is not null)
        {
            foreach (var monster in ModelDb.Monsters)
                ____discoveredMonsterIds.Add(monster.Id);
        }

        if (____discoveredEncounterIds is not null)
        {
            foreach (var encounter in ModelDb.AllEncounters)
                ____discoveredEncounterIds.Add(encounter.Id);
        }
    }
}
