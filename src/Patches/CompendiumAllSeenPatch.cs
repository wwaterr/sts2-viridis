using System;
using System.Linq;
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
using ViridisCombat;

namespace Viridis.Patches;

/// <summary>
/// 百科大全调试显示：只作用于 solo 版本程序集内的模型。
/// AllSeen 按已遇见展示，AllUnseen 按未遇见展示；两种模式都只影响本次进程的 UI 集合，不写真实存档。
/// </summary>
internal static class CompendiumScope
{
    public static bool IsViridis(CardModel card) => CombatVariant.OwnsModel(card);
    public static bool IsViridis(RelicModel relic) => CombatVariant.OwnsModel(relic);
    public static bool IsViridis(PotionModel potion) => CombatVariant.OwnsModel(potion);
    public static bool IsViridis(MonsterModel monster) => CombatVariant.OwnsModel(monster);
    public static bool IsViridis(EncounterModel encounter) => CombatVariant.OwnsModel(encounter);
}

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
                foreach (var card in ModelDb.AllCards)
                {
                    if (CompendiumScope.IsViridis(card))
                        ____seenCards.Add(card.Id);
                }
                break;
            case CompendiumDebugMode.AllUnseen:
                ____seenCards.RemoveWhere(id => ModelDb.AllCards.Any(card => card.Id == id && CompendiumScope.IsViridis(card)));
                break;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch("GetCardVisibility")]
    public static void AfterGetCardVisibility(CardModel card, ref ModelVisibility __result)
    {
        if (!CompendiumScope.IsViridis(card))
            return;

        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen when __result != ModelVisibility.Visible:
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
        if (holder.CardModel is not { } card || !CompendiumScope.IsViridis(card))
            return true;

        if (ViridisSettings.CompendiumMode == CompendiumDebugMode.AllUnseen)
            return false;

        if (ViridisSettings.CompendiumMode != CompendiumDebugMode.AllSeen)
            return true;

        if (____grid is null)
            return false;

        ____lastHoveredControl = holder;
        List<CardModel> visible = ____grid.VisibleCards.ToList();
        int idx = visible.IndexOf(card);
        if (idx < 0)
        {
            visible.Add(card);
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
            case CompendiumDebugMode.AllSeen:
                seenRelics.UnionWith(ModelDb.AllRelics.Where(CompendiumScope.IsViridis));
                break;
            case CompendiumDebugMode.AllUnseen:
                seenRelics.RemoveWhere(CompendiumScope.IsViridis);
                break;
        }
    }
}

[HarmonyPatch(typeof(NRelicCollectionEntry), nameof(NRelicCollectionEntry.Create))]
public static class CompendiumRelicEntryAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(RelicModel relic, ref ModelVisibility visibility)
    {
        if (!CompendiumScope.IsViridis(relic))
            return;

        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen when visibility != ModelVisibility.Visible:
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
    public static void Postfix(RelicModel relic, ref bool __result)
    {
        if (!CompendiumScope.IsViridis(relic))
            return;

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
            case CompendiumDebugMode.AllSeen:
                seenPotions.UnionWith(ModelDb.AllPotions.Where(CompendiumScope.IsViridis));
                break;
            case CompendiumDebugMode.AllUnseen:
                seenPotions.RemoveWhere(CompendiumScope.IsViridis);
                break;
        }
    }
}

[HarmonyPatch(typeof(NLabPotionHolder), nameof(NLabPotionHolder.Create))]
public static class CompendiumPotionHolderAllSeenPatch
{
    [HarmonyPrefix]
    public static void Prefix(PotionModel potion, ref ModelVisibility visibility)
    {
        if (!CompendiumScope.IsViridis(potion))
            return;

        switch (ViridisSettings.CompendiumMode)
        {
            case CompendiumDebugMode.AllSeen when visibility != ModelVisibility.Visible:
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
                    {
                        if (CompendiumScope.IsViridis(monster))
                            ____discoveredMonsterIds.Add(monster.Id);
                    }
                }

                if (____discoveredEncounterIds is not null)
                {
                    foreach (var encounter in ModelDb.AllEncounters)
                    {
                        if (CompendiumScope.IsViridis(encounter))
                            ____discoveredEncounterIds.Add(encounter.Id);
                    }
                }
                break;
            case CompendiumDebugMode.AllUnseen:
                if (____discoveredMonsterIds is not null)
                {
                    foreach (var monster in ModelDb.Monsters)
                    {
                        if (CompendiumScope.IsViridis(monster))
                            ____discoveredMonsterIds.Remove(monster.Id);
                    }
                }

                if (____discoveredEncounterIds is not null)
                {
                    foreach (var encounter in ModelDb.AllEncounters)
                    {
                        if (CompendiumScope.IsViridis(encounter))
                            ____discoveredEncounterIds.Remove(encounter.Id);
                    }
                }
                break;
        }
    }
}
