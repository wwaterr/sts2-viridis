using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace Viridis.Patches;

/// <summary>
/// 修复中文标题含「苔」（U+82D4，cid34122）时，在 MSDF 模式下因字体轮廓在 (142,318) 处
/// 存在 1 单位 180° 折返尖刺导致左下象限符号距离翻转、出现奶油色梯形伪影的问题。
/// 仅在标题含「苔」时将该 Label 的 font 覆盖为关闭 MSDF 的同款 FontVariation，
/// 标题变更（如对象池复用）不含「苔」时自动恢复原始字体。
/// </summary>
[HarmonyPatch(typeof(NCard), "Reload")]
internal static class BittercressTitleFontPatch
{
    private const string SourceFontPath = "res://fonts/zhs/NotoSansMonoCJKsc-Regular.otf";
    private const string ThemeFontOverrideKey = "font";

    private sealed class FontBox(Font? original)
    {
        public Font? Original { get; } = original;
    }

    private static readonly AccessTools.FieldRef<NCard, Label?> TitleLabelRef =
        AccessTools.FieldRefAccess<NCard, Label?>("_titleLabel");

    private static readonly ConditionalWeakTable<Label, FontBox> SavedFonts = new();
    private static readonly object InitLock = new();
    private static bool _initAttempted;
    private static FontVariation? _nonMsdfTitleFont;

    private static FontVariation? GetNonMsdfTitleFont()
    {
        if (_initAttempted)
            return _nonMsdfTitleFont;

        lock (InitLock)
        {
            if (_initAttempted)
                return _nonMsdfTitleFont;
            _initAttempted = true;

            try
            {
                var source = GD.Load<FontFile>(SourceFontPath);
                if (source is null || source.Data is null || source.Data.Length == 0)
                {
                    Log.Warn($"[{ModEntry.ModId}] BittercressTitleFontPatch: failed to load font data from {SourceFontPath}");
                    return null;
                }

                var fontFile = new FontFile
                {
                    Data = source.Data,
                    MultichannelSignedDistanceField = false,
                    Antialiasing = TextServer.FontAntialiasing.Gray,
                    GenerateMipmaps = true,
                };

                _nonMsdfTitleFont = new FontVariation
                {
                    BaseFont = fontFile,
                    VariationTransform = new Transform2D(0.95f, 0f, 0f, 0.95f, 0f, 0f),
                    BaselineOffset = -0.05f,
                    SpacingGlyph = 1,
                };
            }
            catch (Exception ex)
            {
                Log.Warn($"[{ModEntry.ModId}] BittercressTitleFontPatch: failed to build non-MSDF title font: {ex.Message}");
                _nonMsdfTitleFont = null;
            }

            return _nonMsdfTitleFont;
        }
    }

    private static void Postfix(NCard __instance)
    {
        Label? label = TitleLabelRef(__instance);
        if (label is null)
            return;

        string text = label.Text ?? string.Empty;
        if (text.Contains('苔'))
        {
            FontVariation? replacement = GetNonMsdfTitleFont();
            if (replacement is null)
                return;

            if (!SavedFonts.TryGetValue(label, out _))
            {
                Font? original = label.HasThemeFontOverride(ThemeFontOverrideKey)
                    ? label.GetThemeFont(ThemeFontOverrideKey)
                    : null;
                SavedFonts.Add(label, new FontBox(original));
            }

            label.AddThemeFontOverride(ThemeFontOverrideKey, replacement);
        }
        else if (SavedFonts.TryGetValue(label, out FontBox? saved))
        {
            if (saved.Original is not null)
                label.AddThemeFontOverride(ThemeFontOverrideKey, saved.Original);
            else
                label.RemoveThemeFontOverride(ThemeFontOverrideKey);

            SavedFonts.Remove(label);
        }
    }
}
