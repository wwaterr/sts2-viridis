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
/// 百科大全调试显示：AllSeen 把条目按已遇见展示，AllUnseen 按未遇见展示。
/// 两种模式都只影响本次进程的 UI 集合，不写真实存档。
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
        if (____seenCards is null)
            return;

        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen:
                if (____allCards is not null)
                {
                    foreach (var card in ____allCards)
                        ____seenCards.Add(card.Id);
                }

                foreach (var card in ModelDb.AllCards)
                    ____seenCards.Add(card.Id);
                break;
            case CompendiumDebugMode.AllUnseen:
                ____seenCards.Clear();
                break;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch("GetCardVisibility")]
    public static void AfterGetCardVisibility(ref ModelVisibility __result)
    {
        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen when __result == ModelVisibility.NotSeen:
                __result = ModelVisibility.Visible;
                break;
            case CompendiumDebugMode.AllUnseen:
                __result = ModelVisibility.NotSeen;
                break;
        }
    }
}

/// <summary>
/// NCardLibrary.ShowCardDetail 会直接检查 SaveManager 的已发现卡牌；
/// 全遇见调试模式下改为基于当前可见卡牌列表打开放大检视。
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
        if (ViridisSettings.CompendiumMode == CompendiumDebugMode.AllUnseen)
            return false;

        if (ViridisSettings.CompendiumMode != CompendiumDebugMode.AllSeen)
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
        if (seenRelics is null)
            return;

        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen when allUnlockedRelics is not null:
                seenRelics.UnionWith(allUnlockedRelics);
                break;
            case CompendiumDebugMode.AllUnseen:
                seenRelics.Clear();
                break;
        }
    }
}

[HarmonyPatch(typeof(NRelicCollectionEntry), nameof(NRelicCollectionEntry.Create))]
public static class CompendiumRelicEntryAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(ref ModelVisibility visibility)
    {
        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen when visibility == ModelVisibility.NotSeen:
                visibility = ModelVisibility.Visible;
                break;
            case CompendiumDebugMode.AllUnseen:
                visibility = ModelVisibility.NotSeen;
                break;
        }
    }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.IsRelicSeen))]
public static class CompendiumRelicInspectSeenPatch
{
    [HarmonyPostfix]
    public static void Postfix(ref bool __result)
    {
        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen:
                __result = true;
                break;
            case CompendiumDebugMode.AllUnseen:
                __result = false;
                break;
        }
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
        if (seenPotions is null)
            return;

        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen when allUnlockedPotions is not null:
                seenPotions.UnionWith(allUnlockedPotions);
                break;
            case CompendiumDebugMode.AllUnseen:
                seenPotions.Clear();
                break;
        }
    }
}

[HarmonyPatch(typeof(NLabPotionHolder), nameof(NLabPotionHolder.Create))]
public static class CompendiumPotionHolderAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(ref ModelVisibility visibility)
    {
        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen when visibility == ModelVisibility.NotSeen:
                visibility = ModelVisibility.Visible;
                break;
            case CompendiumDebugMode.AllUnseen:
                visibility = ModelVisibility.NotSeen;
                break;
        }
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
        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen:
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
                break;
            case CompendiumDebugMode.AllUnseen:
                ____discoveredMonsterIds?.Clear();
                ____discoveredEncounterIds?.Clear();
                break;
        }
    }
}
