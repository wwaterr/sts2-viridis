using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Cards;
using Viridis.Cards;

namespace Viridis.Patches;

/// <summary>
/// 调整《不要叶绿素了😭》卡面描述字号，使三行文本每行均不自动换行。
/// 仅通过 BBCode 标签修改该卡自身的描述文本，不改动任何主题字号覆盖，以免影响其他卡牌。
/// </summary>
[HarmonyPatch(typeof(NCard), "Reload")]
internal static class NoMoreChlorophyllFontPatch
{
    private const int DescriptionFontSize = 15;
    private static readonly AccessTools.FieldRef<NCard, RichTextLabel?> DescriptionLabelRef =
        AccessTools.FieldRefAccess<NCard, RichTextLabel?>("_descriptionLabel");

    private static void Postfix(NCard __instance)
    {
        if (__instance.Model is not NoMoreChlorophyll)
            return;

        RichTextLabel? label = DescriptionLabelRef(__instance);
        if (label is null)
            return;

        string text = label.Text ?? string.Empty;
        if (text.Length > 0 && !text.StartsWith("[font_size=", StringComparison.Ordinal))
            label.Text = $"[font_size={DescriptionFontSize}]{text}[/font_size]";
    }
}
