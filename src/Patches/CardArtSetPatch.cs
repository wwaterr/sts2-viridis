using System.Collections.Concurrent;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cards;
using Viridis.Config;

namespace Viridis.Patches;

/// <summary>
/// 卡绘套装解析器：
/// 1. 模组配置选择「第二套卡绘」时，优先加载 res://Viridis/images/cards_alt/&lt;snake_case_class&gt;.ctex；
/// 2. 第一套模式（或第二套缺图回退）时，若卡牌原路径为占位图但 res://Viridis/images/cards/&lt;snake_case_class&gt;.ctex 已存在，
///    则自动使用该第一套新卡图，无需手动修改卡牌 C# 基类。
/// 同时覆写 CardModel.PortraitPath、CardModel.BigPortrait 与 CardModel.AllPortraitPaths，
/// 确保小图与放大检视（NInspectCardScreen）显示完全一致。
/// </summary>
public static class CardArtSetResolver
{
    public const string DefaultCardsDir = "res://Viridis/images/cards";
    public const string AlternateCardsDir = "res://Viridis/images/cards_alt";

    private static readonly ConcurrentDictionary<Type, string> _defaultPathByType = new();
    private static readonly ConcurrentDictionary<Type, string> _altPathByType = new();
    private static readonly ConcurrentDictionary<string, bool> _existsCache = new(StringComparer.Ordinal);

    public static string GetDefaultSnakePortraitPath(CardModel card)
    {
        return _defaultPathByType.GetOrAdd(card.GetType(), CultivateCard.PortraitFor);
    }

    public static string GetAlternatePortraitPath(CardModel card)
    {
        return _altPathByType.GetOrAdd(card.GetType(), static t =>
        {
            string snake = JsonNamingPolicy.SnakeCaseLower.ConvertName(t.Name);
            return $"{AlternateCardsDir}/{snake}.ctex";
        });
    }

    public static bool TryGetDefaultSnakePortraitPath(CardModel card, out string set1Path)
    {
        set1Path = GetDefaultSnakePortraitPath(card);
        return _existsCache.GetOrAdd(set1Path, static path => ResourceLoader.Exists(path));
    }

    public static bool TryGetAlternatePortraitPath(CardModel card, out string altPath)
    {
        altPath = GetAlternatePortraitPath(card);
        return _existsCache.GetOrAdd(altPath, static path => ResourceLoader.Exists(path));
    }

    public static bool IsPlaceholderPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return true;

        return path.EndsWith("/card_placeholder.ctex", StringComparison.Ordinal)
            || path.EndsWith("/card_placeholder_ancient.ctex", StringComparison.Ordinal);
    }

    public static bool TryResolveOverridePath(CultivateCard card, string? currentPath, out string resolvedPath)
    {
        // Use the live setting even if the original portrait was already cached.
        if (card is MountainHedge)
        {
            resolvedPath = MountainHedge.CurrentPortrait;
            return true;
        }

        if (ViridisSettings.UseAlternateCardArt
            && TryGetAlternatePortraitPath(card, out string altPath))
        {
            resolvedPath = altPath;
            return true;
        }

        if (IsPlaceholderPath(currentPath)
            && TryGetDefaultSnakePortraitPath(card, out string set1Path))
        {
            resolvedPath = set1Path;
            return true;
        }

        resolvedPath = string.Empty;
        return false;
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.PortraitPath), MethodType.Getter)]
public static class CardArtSetPortraitPathPatch
{
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(CardModel __instance, ref string __result)
    {
        if (__instance is not CultivateCard card)
            return;

        if (CardArtSetResolver.TryResolveOverridePath(card, __result, out string resolvedPath))
            __result = resolvedPath;
    }
}

/// <summary>
/// RitsuLib 的 CardBigPortraitPatch 会直接读取 AssetProfile.PortraitPath 而绕过 CardModel.PortraitPath，
/// 因此这里对 CardModel.BigPortrait 同样做后置覆写，保证放大检视与小图一致。
/// </summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.BigPortrait), MethodType.Getter)]
public static class CardArtSetBigPortraitPatch
{
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(CardModel __instance, ref Texture2D? __result)
    {
        if (__instance is not CultivateCard card)
            return;

        if (!CardArtSetResolver.TryResolveOverridePath(card, card.AssetProfile.PortraitPath, out string resolvedPath))
            return;

        if (ResourceLoader.Load<Texture2D>(resolvedPath) is { } tex)
            __result = tex;
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.AllPortraitPaths), MethodType.Getter)]
public static class CardArtSetAllPortraitPathsPatch
{
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(CardModel __instance, ref IEnumerable<string> __result)
    {
        if (__instance is not CultivateCard)
            return;

        List<string>? extra = null;
        if (CardArtSetResolver.TryGetDefaultSnakePortraitPath(__instance, out string set1Path))
        {
            extra ??= new List<string>(2);
            extra.Add(set1Path);
        }
        if (CardArtSetResolver.TryGetAlternatePortraitPath(__instance, out string altPath))
        {
            extra ??= new List<string>(2);
            extra.Add(altPath);
        }

        if (__instance is MountainHedge && !ViridisSettings.StreamerMode)
            (extra ??= new List<string>()).Add(MountainHedge.SpecialPortrait);

        if (extra is null)
            return;

        var list = __result is null ? new List<string>() : __result.ToList();
        foreach (string path in extra)
        {
            if (!list.Contains(path, StringComparer.Ordinal))
                list.Add(path);
        }
        __result = list;
    }
}
