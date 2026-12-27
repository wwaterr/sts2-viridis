using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using Viridis.Characters;
using Viridis.Config;

namespace Viridis.Patches;

/// <summary>
/// 在角色选择界面与自定义模式选人界面中，选中「小松绿」时显示考子/反踩规则模式切换按钮（完整 / 简洁）。
/// 使用原版按钮贴图，无下方说明文字。
/// </summary>
public static class CharacterSelectHypeModePatch
{
    private const string ButtonNodeName = "ViridisHypeRuleToggle";
    private const string VanillaButtonPath = "res://images/ui/reward_screen/reward_skip_button.png";
    private const string FallbackButtonPath = "res://images/packed/common_ui/event_button.png";
    private const string ZhsSerifFontPath = "res://fonts/zhs/SourceHanSerifSC-Bold.otf";

    private static readonly Color TextCream = new("fff5d7");
    private static readonly Color TextHover = Colors.White;
    private static readonly Color TextOutline = new("140f0c");

    private static readonly FieldInfo? CharSelectSelectedButton =
        AccessTools.Field(typeof(NCharacterSelectScreen), "_selectedButton");
    private static readonly FieldInfo? CharSelectInfoPanel =
        AccessTools.Field(typeof(NCharacterSelectScreen), "_infoPanel");
    private static readonly FieldInfo? CustomRunSelectedButton =
        AccessTools.Field(typeof(NCustomRunScreen), "_selectedButton");

    private static string Loc(string key, string fallback)
    {
        try
        {
            return new LocString("card_keywords", key).GetFormattedText();
        }
        catch
        {
            return fallback;
        }
    }

    private static void RefreshWidget(Control screen, NCharacterSelectButton? selectedButton, Control? anchorPanel)
    {
        try
        {
            if (screen is null || !GodotObject.IsInstanceValid(screen))
                return;

            bool isViridis = selectedButton is not null
                && GodotObject.IsInstanceValid(selectedButton)
                && selectedButton.Character is FusionViridisCharacter;

            var button = screen.GetNodeOrNull<Button>(ButtonNodeName);
            if (!isViridis)
            {
                if (button is not null && GodotObject.IsInstanceValid(button))
                    button.Visible = false;
                return;
            }

            if (button is null || !GodotObject.IsInstanceValid(button))
                button = CreateButton(screen);

            UpdateButtonText(button);
            PositionButton(screen, button, anchorPanel);
            button.Visible = true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[Viridis] CharacterSelectHypeModePatch refresh failed: {ex.Message}");
        }
    }

    private static StyleBoxTexture MakeTextureStyle(Texture2D texture, Color modulate) => new()
    {
        Texture = texture,
        ModulateColor = modulate,
        TextureMarginLeft = 40f,
        TextureMarginRight = 40f,
        TextureMarginTop = 18f,
        TextureMarginBottom = 18f,
        ContentMarginLeft = 28f,
        ContentMarginRight = 28f,
        ContentMarginTop = 10f,
        ContentMarginBottom = 10f
    };

    private static Button CreateButton(Control screen)
    {
        var button = new Button
        {
            Name = ButtonNodeName,
            Flat = false,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(240f, 64f),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            ZIndex = 50
        };

        if (LocManager.Instance.Language == "zhs" && ResourceLoader.Exists(ZhsSerifFontPath)
            && GD.Load<Font>(ZhsSerifFontPath) is { } font)
            button.AddThemeFontOverride("font", font);

        button.AddThemeFontSizeOverride("font_size", 22);
        button.AddThemeColorOverride("font_color", TextCream);
        button.AddThemeColorOverride("font_hover_color", TextHover);
        button.AddThemeColorOverride("font_pressed_color", TextCream);
        button.AddThemeColorOverride("font_outline_color", TextOutline);
        button.AddThemeConstantOverride("outline_size", 3);

        var texture = ResourceLoader.Load<Texture2D>(VanillaButtonPath)
            ?? ResourceLoader.Load<Texture2D>(FallbackButtonPath);

        if (texture is not null)
        {
            button.AddThemeStyleboxOverride("normal", MakeTextureStyle(texture, Colors.White));
            button.AddThemeStyleboxOverride("hover", MakeTextureStyle(texture, new Color(1.12f, 1.12f, 1.08f, 1f)));
            button.AddThemeStyleboxOverride("pressed", MakeTextureStyle(texture, new Color(0.86f, 0.86f, 0.86f, 1f)));
            button.AddThemeStyleboxOverride("hover_pressed", MakeTextureStyle(texture, new Color(0.92f, 0.92f, 0.90f, 1f)));
        }
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        button.Pressed += () =>
        {
            var next = ViridisSettings.IsFullHypeMode ? HypeRuleMode.Simple : HypeRuleMode.Full;
            ViridisSettings.SetHypeRuleMode(next);
            UpdateButtonText(button);
        };

        screen.AddChild(button);
        return button;
    }

    private static void UpdateButtonText(Button button)
    {
        bool full = ViridisSettings.IsFullHypeMode;
        button.Text = full
            ? Loc("VIRIDIS_CHAR_SELECT_HYPE_MODE.full_button", "考子/反踩：完整")
            : Loc("VIRIDIS_CHAR_SELECT_HYPE_MODE.simple_button", "考子/反踩：简洁");
    }

    private static void PositionButton(Control screen, Button button, Control? anchorPanel)
    {
        var vpSize = screen.GetViewportRect().Size;
        if (anchorPanel is not null && GodotObject.IsInstanceValid(anchorPanel) && anchorPanel.IsInsideTree())
        {
            var infoRect = anchorPanel.GetGlobalRect();
            var screenOrigin = screen.GetGlobalPosition();
            float x = Math.Max(24f, infoRect.Position.X - screenOrigin.X);
            float y = Math.Clamp(infoRect.End.Y - screenOrigin.Y + 14f, 80f, Math.Max(80f, vpSize.Y - 220f));
            button.Position = new Vector2(x, y);
            return;
        }

        // Fallback for custom run screen: lower-left clear of the character row & embark button.
        button.Position = new Vector2(36f, Math.Max(120f, vpSize.Y - 280f));
    }

    [HarmonyPatch(typeof(NCharacterSelectScreen))]
    public static class CharacterSelectScreenPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch("_Ready")]
        public static void PostfixReady(NCharacterSelectScreen __instance)
            => RefreshWidget(__instance,
                CharSelectSelectedButton?.GetValue(__instance) as NCharacterSelectButton,
                CharSelectInfoPanel?.GetValue(__instance) as Control);

        [HarmonyPostfix]
        [HarmonyPatch("OnSubmenuOpened")]
        public static void PostfixOpened(NCharacterSelectScreen __instance)
            => RefreshWidget(__instance,
                CharSelectSelectedButton?.GetValue(__instance) as NCharacterSelectButton,
                CharSelectInfoPanel?.GetValue(__instance) as Control);

        [HarmonyPostfix]
        [HarmonyPatch("SelectCharacter")]
        public static void PostfixSelect(NCharacterSelectScreen __instance)
            => RefreshWidget(__instance,
                CharSelectSelectedButton?.GetValue(__instance) as NCharacterSelectButton,
                CharSelectInfoPanel?.GetValue(__instance) as Control);
    }

    [HarmonyPatch(typeof(NCustomRunScreen))]
    public static class CustomRunScreenPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch("_Ready")]
        public static void PostfixReady(NCustomRunScreen __instance)
            => RefreshWidget(__instance,
                CustomRunSelectedButton?.GetValue(__instance) as NCharacterSelectButton,
                null);

        [HarmonyPostfix]
        [HarmonyPatch("OnSubmenuOpened")]
        public static void PostfixOpened(NCustomRunScreen __instance)
            => RefreshWidget(__instance,
                CustomRunSelectedButton?.GetValue(__instance) as NCharacterSelectButton,
                null);

        [HarmonyPostfix]
        [HarmonyPatch("SelectCharacter")]
        public static void PostfixSelect(NCustomRunScreen __instance)
            => RefreshWidget(__instance,
                CustomRunSelectedButton?.GetValue(__instance) as NCharacterSelectButton,
                null);
    }
}
