using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary;
using Viridis.Cards;
using Viridis.Config;

namespace Viridis.Patches;

/// <summary>
/// 隔离乐曲事件与 flos 模板卡在百科卡牌库中的可见性：
/// 默认隐藏所有 <see cref="SongPlaceholderCard"/>；当开启特殊开关
/// <see cref="ViridisSettings.ShowIsolatedSongCardsInLibrary"/> 时，在百科卡牌库中实时显现。
/// </summary>
internal static class IsolatedSongLibraryHelper
{
    internal static void SyncIsolatedCardsInGrid(List<CardModel>? allCards)
    {
        if (allCards is null)
            return;

        if (!ViridisSettings.ShowIsolatedSongCardsInLibrary)
        {
            allCards.RemoveAll(static c => c is SongPlaceholderCard);
            return;
        }

        var existingIds = new HashSet<ModelId>(allCards.Select(static c => c.Id));
        foreach (CardModel card in SongGachaCatalog.AllCanonicalCards)
        {
            if (existingIds.Add(card.Id))
                allCards.Add(card);
        }
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.ShouldShowInCardLibrary), MethodType.Getter)]
public static class IsolatedSongCardLibraryVisibilityPatch
{
    [HarmonyPostfix]
    public static void Postfix(CardModel __instance, ref bool __result)
    {
        if (__instance is SongPlaceholderCard && !ViridisSettings.ShowIsolatedSongCardsInLibrary)
            __result = false;
    }
}

[HarmonyPatch(typeof(NCardLibraryGrid), nameof(NCardLibraryGrid.RefreshVisibility))]
public static class IsolatedSongGridRefreshPatch
{
    [HarmonyPrefix]
    public static void Prefix(List<CardModel>? ____allCards)
    {
        IsolatedSongLibraryHelper.SyncIsolatedCardsInGrid(____allCards);
    }
}

[HarmonyPatch]
public static class IsolatedSongGridFilterPatch
{
    private static IEnumerable<MethodBase> TargetMethods() =>
        typeof(NCardLibraryGrid)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(static m => m.Name == nameof(NCardLibraryGrid.FilterCards));

    [HarmonyPrefix]
    public static void Prefix(List<CardModel>? ____allCards, ref Func<CardModel, bool>? filter)
    {
        IsolatedSongLibraryHelper.SyncIsolatedCardsInGrid(____allCards);

        if (ViridisSettings.ShowIsolatedSongCardsInLibrary)
            return;

        Func<CardModel, bool>? orig = filter;
        filter = card => card is not SongPlaceholderCard && (orig?.Invoke(card) ?? true);
    }
}
