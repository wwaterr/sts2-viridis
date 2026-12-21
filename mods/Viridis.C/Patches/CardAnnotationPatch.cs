using System.Reflection;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Viridis.Cards;

namespace Viridis.Patches;

/// <summary>
/// 从 res://Viridis/B/data/card_annotations.json 加载每张卡牌的「自由注释文本」，
/// 并在悬停提示中以与 Viridis 卡牌边框一致的浅绿色文本框样式一同展示。
/// </summary>
public static class ViridisCardAnnotations
{
    private const string AnnotationsPath = "res://Viridis/C/data/card_annotations.json";
    public const string AnnotationLocKey = "VIRIDIS_CARD_FUSION_ANNOTATION.template";
    public const string AnnotationTipId = $"LocString with Description=card_keywords.{AnnotationLocKey}";

    private static readonly object _loadLock = new();
    private static bool _loaded;
    private static Dictionary<string, string> _byClass = new(StringComparer.Ordinal);
    private static ShaderMaterial? _viridisTipBgMaterial;

    private static void EnsureLoaded()
    {
        if (_loaded)
            return;

        lock (_loadLock)
        {
            if (_loaded)
                return;

            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                if (Godot.FileAccess.FileExists(AnnotationsPath))
                {
                    string json = Godot.FileAccess.GetFileAsString(AnnotationsPath);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in doc.RootElement.EnumerateObject())
                        {
                            string? raw = null;
                            if (prop.Value.ValueKind == JsonValueKind.String)
                            {
                                raw = prop.Value.GetString();
                            }
                            else if (prop.Value.ValueKind == JsonValueKind.Object
                                     && prop.Value.TryGetProperty("text", out var textEl)
                                     && textEl.ValueKind == JsonValueKind.String)
                            {
                                raw = textEl.GetString();
                            }

                            if (!string.IsNullOrWhiteSpace(raw))
                                map[prop.Name] = raw.Trim();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[{ModEntry.ModId}] Failed to parse {AnnotationsPath}: {ex}");
            }

            _byClass = map;
            _loaded = true;
        }
    }

    public static void Reload()
    {
        lock (_loadLock)
        {
            _loaded = false;
        }
        EnsureLoaded();
    }

    public static string? GetText(CardModel? card)
    {
        if (card is null)
            return null;

        return GetText(card.GetType());
    }

    public static string? GetText(Type cardType)
    {
        // 两套牌的类短名可以相同。只查 B 版真正的牌，避免给 A 版同名牌加注释。
        if (!typeof(CultivateCard).IsAssignableFrom(cardType))
            return null;

        EnsureLoaded();
        return _byClass.TryGetValue(cardType.Name, out string? text) && !string.IsNullOrWhiteSpace(text)
            ? text
            : null;
    }

    public static HoverTip BuildHoverTip(string text)
    {
        var loc = new LocString("card_keywords", AnnotationLocKey);
        loc.Add("Text", text);
        return new HoverTip(loc);
    }

    public static ShaderMaterial? GetViridisTipMaterial()
    {
        if (_viridisTipBgMaterial is not null)
            return _viridisTipBgMaterial;

        try
        {
            var shader = GD.Load<Shader>("res://shaders/hsv.gdshader");
            if (shader is null)
                return null;

            // 沿用 hsv.gdshader 将原版深蓝青 hover_tip 重着色为与 Viridis 卡框一致的浅绿色 (#8eb056 系)
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("h", 0.73f);
            mat.SetShaderParameter("s", 1.25f);
            mat.SetShaderParameter("v", 1.80f);
            _viridisTipBgMaterial = mat;
            return mat;
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] Failed to build Viridis hover tip material: {ex.Message}");
            return null;
        }
    }
}

/// <summary>在卡牌 HoverTips 最前面注入自由注释文本气泡（与其它提示框同规格）。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.HoverTips), MethodType.Getter)]
public static class CardAnnotationHoverTipsPatch
{
    [HarmonyPostfix]
    public static void Postfix(CardModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        string? annotation = ViridisCardAnnotations.GetText(__instance);
        if (string.IsNullOrWhiteSpace(annotation) || __result is null)
            return;

        var list = __result.ToList();
        if (list.Any(t => t.Id == ViridisCardAnnotations.AnnotationTipId))
            return;
        list.Insert(0, ViridisCardAnnotations.BuildHoverTip(annotation));
        __result = list;
    }
}

/// <summary>将自由注释文本 HoverTip 的背景底色调整为与 Viridis 卡牌边框一致的浅绿色。</summary>
[HarmonyPatch(typeof(NHoverTipSet), "Init")]
public static class CardAnnotationHoverTipStylePatch
{
    private static readonly FieldInfo? TextContainerField =
        AccessTools.Field(typeof(NHoverTipSet), "_textHoverTipContainer");

    [HarmonyPostfix]
    public static void Postfix(NHoverTipSet __instance, IEnumerable<IHoverTip> hoverTips)
    {
        if (TextContainerField?.GetValue(__instance) is not Container container || hoverTips is null)
            return;

        ShaderMaterial? mat = ViridisCardAnnotations.GetViridisTipMaterial();
        if (mat is null)
            return;

        var annotationTexts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tip in hoverTips)
        {
            if (tip is HoverTip ht && ht.Id == ViridisCardAnnotations.AnnotationTipId && !string.IsNullOrEmpty(ht.Description))
                annotationTexts.Add(ht.Description);
        }

        if (annotationTexts.Count == 0)
            return;

        foreach (Node child in container.GetChildren())
        {
            var titleLbl = child.GetNodeOrNull<Control>("%Title");
            var descLbl = child.GetNodeOrNull<RichTextLabel>("%Description");
            var bg = child.GetNodeOrNull<CanvasItem>("%Bg");
            if (descLbl is null || bg is null)
                continue;

            bool isTitleHidden = titleLbl is null || !titleLbl.Visible;
            if (isTitleHidden && annotationTexts.Contains(descLbl.Text))
                bg.Material = mat;
        }
    }
}
