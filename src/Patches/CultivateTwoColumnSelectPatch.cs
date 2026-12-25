using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;

namespace Viridis.Patches;

/// <summary>
/// 选择栽培对象时，左列为手牌或栽培中，右列为待收获。
/// </summary>
public static class CultivateTwoColumnSelectPatch
{
    private const string RootNodeName = "ViridisTwoColumnSelect";

    private static readonly Color SprucePanelBg = new(0.063f, 0.149f, 0.141f, 0.95f);
    private static readonly Color GoldLight = new("f4d47a");
    private static readonly Color Parchment = new("edd6ae");
    private static readonly Color ParchmentDim = new("caa978");
    private static readonly Color InkColor = new("2f170d");

    private static readonly FieldInfo? CardsField =
        AccessTools.Field(typeof(NCardGridSelectionScreen), "_cards");
    private static readonly FieldInfo? GridField =
        AccessTools.Field(typeof(NCardGridSelectionScreen), "_grid");
    private static readonly FieldInfo? SelectedCardsField =
        AccessTools.Field(typeof(NSimpleCardSelectScreen), "_selectedCards");
    private static readonly MethodInfo? OnCardClickedMethod =
        AccessTools.Method(typeof(NSimpleCardSelectScreen), "OnCardClicked", [typeof(CardModel)]);
    private static readonly MethodInfo? ShowCardDetailMethod =
        AccessTools.Method(typeof(NCardGridSelectionScreen), "ShowCardDetail", [typeof(CardModel)]);

    private sealed class Session
    {
        public required IReadOnlyList<CardModel> LeftCards;
        public required IReadOnlyList<CardModel> RightCards;
        public required HashSet<CardModel> AllCards;
        public required string LeftTitleKey;
        public required string LeftTitleFallback;
        public required string RightTitleKey;
        public required string RightTitleFallback;
    }

    private static Session? _pending;

    public static void BeginSession(IReadOnlyList<CardModel> growingCards, IReadOnlyList<CardModel> readyCards)
        => BeginSession(
            growingCards,
            readyCards,
            "VIRIDIS_CULTIVATE_FUSION_SELECT.cultivating_column",
            "栽培中",
            "VIRIDIS_CULTIVATE_FUSION_SELECT.ready_column",
            "已成熟");

    public static void BeginSession(
        IReadOnlyList<CardModel> leftCards,
        IReadOnlyList<CardModel> rightCards,
        string leftTitleKey,
        string leftTitleFallback,
        string rightTitleKey,
        string rightTitleFallback)
    {
        var all = new HashSet<CardModel>(leftCards.Concat(rightCards));
        _pending = new Session
        {
            LeftCards = leftCards,
            RightCards = rightCards,
            AllCards = all,
            LeftTitleKey = leftTitleKey,
            LeftTitleFallback = leftTitleFallback,
            RightTitleKey = rightTitleKey,
            RightTitleFallback = rightTitleFallback
        };
    }

    public static void ClearSession() => _pending = null;

    private static string Localize(string key, string fallback)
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

    [HarmonyPatch(typeof(NSimpleCardSelectScreen), "ConnectSignalsAndInitGrid")]
    public static class InitTwoColumnPostfix
    {
        [HarmonyPostfix]
        public static void Postfix(NSimpleCardSelectScreen __instance)
        {
            var session = _pending;
            if (session is null)
                return;

            try
            {
                if (CardsField?.GetValue(__instance) is not IReadOnlyList<CardModel> screenCards)
                    return;

                if (screenCards.Count != session.AllCards.Count || !screenCards.All(c => session.AllCards.Contains(c)))
                    return;

                if (GridField?.GetValue(__instance) is Control grid)
                    grid.Visible = false;

                if (__instance.GetNodeOrNull<Control>(RootNodeName) is { } existing)
                    existing.QueueFree();

                var root = new Control
                {
                    Name = RootNodeName,
                    AnchorLeft = 0f,
                    AnchorTop = 0f,
                    AnchorRight = 1f,
                    AnchorBottom = 1f,
                    OffsetLeft = 70f,
                    OffsetRight = -70f,
                    OffsetTop = 95f,
                    OffsetBottom = -185f,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };

                var columns = new HBoxContainer
                {
                    AnchorLeft = 0f,
                    AnchorTop = 0f,
                    AnchorRight = 1f,
                    AnchorBottom = 1f,
                    OffsetLeft = 0f,
                    OffsetTop = 0f,
                    OffsetRight = 0f,
                    OffsetBottom = 0f,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                columns.AddThemeConstantOverride("separation", 36);
                root.AddChild(columns);

                var holders = new List<NGridCardHolder>();
                var selectionVisuals = new List<(CardModel Card, NCard CardNode, Panel Highlight)>();
                root.TreeExiting += () =>
                {
                    foreach (var vis in selectionVisuals)
                    {
                        try
                        {
                            if (GodotObject.IsInstanceValid(vis.CardNode) && GodotObject.IsInstanceValid(vis.CardNode.CardHighlight))
                                vis.CardNode.CardHighlight.AnimHideInstantly();
                        }
                        catch
                        {
                            // Tearing down
                        }
                    }
                    foreach (var h in holders)
                    {
                        try
                        {
                            if (GodotObject.IsInstanceValid(h))
                                NHoverTipSet.Remove(h);
                        }
                        catch
                        {
                            // Tearing down
                        }
                    }
                };

                __instance.AddChild(root);

                BuildColumn(
                    columns,
                    __instance,
                    Localize(session.LeftTitleKey, session.LeftTitleFallback),
                    session.LeftCards,
                    holders,
                    selectionVisuals);
                BuildColumn(
                    columns,
                    __instance,
                    Localize(session.RightTitleKey, session.RightTitleFallback),
                    session.RightCards,
                    holders,
                    selectionVisuals);
            }
            catch (Exception e)
            {
                Log.Error($"[Cultivate] CultivateTwoColumnSelectPatch failed: {e}");
            }
        }
    }

    [HarmonyPatch(typeof(NSimpleCardSelectScreen), "PeekButtonTargets", MethodType.Getter)]
    public static class PeekTargetsPostfix
    {
        [HarmonyPostfix]
        public static void Postfix(NSimpleCardSelectScreen __instance, ref IEnumerable<Control> __result)
        {
            var twoCol = __instance.GetNodeOrNull<Control>(RootNodeName);
            if (twoCol is null || !GodotObject.IsInstanceValid(twoCol))
                return;

            __result = (__result ?? []).Append(twoCol).ToList();
        }
    }

    private static void BuildColumn(
        Control parentColumns,
        NSimpleCardSelectScreen screen,
        string titleText,
        IReadOnlyList<CardModel> cards,
        List<NGridCardHolder> holders,
        List<(CardModel Card, NCard CardNode, Panel Highlight)> selectionVisuals)
    {
        var panelStyle = new StyleBoxFlat
        {
            BgColor = SprucePanelBg,
            BorderColor = ParchmentDim,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
            ContentMarginLeft = 20,
            ContentMarginRight = 20,
            ContentMarginTop = 16,
            ContentMarginBottom = 16,
            ShadowColor = new Color(0f, 0f, 0f, 0.45f),
            ShadowSize = 8
        };

        var panel = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        parentColumns.AddChild(panel);

        var vbox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        vbox.AddThemeConstantOverride("separation", 12);
        panel.AddChild(vbox);

        var header = new Label
        {
            Text = titleText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        header.AddThemeFontSizeOverride("font_size", 28);
        header.AddThemeColorOverride("font_color", GoldLight);
        header.AddThemeColorOverride("font_outline_color", InkColor);
        header.AddThemeConstantOverride("outline_size", 3);
        vbox.AddChild(header);

        var sep = new ColorRect
        {
            CustomMinimumSize = new Vector2(0f, 2f),
            Color = new Color(ParchmentDim.R, ParchmentDim.G, ParchmentDim.B, 0.45f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        vbox.AddChild(sep);

        if (cards.Count == 0)
        {
            var empty = new Label
            {
                Text = Localize("VIRIDIS_CULTIVATE_FUSION_SELECT.empty_column", "无"),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            empty.AddThemeFontSizeOverride("font_size", 24);
            empty.AddThemeColorOverride("font_color", ParchmentDim);
            empty.AddThemeColorOverride("font_outline_color", InkColor);
            empty.AddThemeConstantOverride("outline_size", 2);
            vbox.AddChild(empty);
            return;
        }

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        vbox.AddChild(scroll);

        var center = new CenterContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        scroll.AddChild(center);

        int colCount = cards.Count <= 4 ? 2 : 3;
        var grid = new GridContainer
        {
            Columns = colCount,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 14);
        center.AddChild(grid);

        const float cellW = 236f;
        const float cellH = 326f;
        const float cardScale = 0.74f;

        foreach (var card in cards)
        {
            var cell = new Control
            {
                CustomMinimumSize = new Vector2(cellW, cellH),
                Size = new Vector2(cellW, cellH),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };

            var cardNode = NCard.Create(card, ModelVisibility.Visible);
            if (cardNode is null)
                continue;

            var holder = NGridCardHolder.Create(cardNode);
            if (holder is null)
            {
                cardNode.QueueFree();
                continue;
            }

            var capturedCardNode = cardNode;
            Action? refreshVisuals = null;
            refreshVisuals = () =>
            {
                if (!GodotObject.IsInstanceValid(capturedCardNode))
                    return;
                capturedCardNode.Ready -= refreshVisuals!;
                if (capturedCardNode.IsNodeReady())
                    capturedCardNode.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            };
            cardNode.Ready += refreshVisuals;

            var highlightStyle = new StyleBoxFlat
            {
                BgColor = new Color(GoldLight.R, GoldLight.G, GoldLight.B, 0.18f),
                BorderColor = GoldLight,
                BorderWidthLeft = 4,
                BorderWidthTop = 4,
                BorderWidthRight = 4,
                BorderWidthBottom = 4,
                CornerRadiusTopLeft = 16,
                CornerRadiusTopRight = 16,
                CornerRadiusBottomLeft = 16,
                CornerRadiusBottomRight = 16,
                ShadowColor = new Color(GoldLight.R, GoldLight.G, GoldLight.B, 0.65f),
                ShadowSize = 14
            };
            var highlight = new Panel
            {
                Name = "SelectionHighlight",
                Position = new Vector2(-2f, -2f),
                Size = new Vector2(cellW + 4f, cellH + 4f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false
            };
            highlight.AddThemeStyleboxOverride("panel", highlightStyle);
            cell.AddChild(highlight);
            selectionVisuals.Add((card, cardNode, highlight));

            grid.AddChild(cell);
            cell.AddChild(holder);
            holder.Position = new Vector2(cellW * 0.5f, cellH * 0.5f);
            holder.Scale = new Vector2(cardScale, cardScale);
            holder.SetClickable(true);

            if (cardNode.IsNodeReady())
                refreshVisuals();
            else
                Callable.From(refreshVisuals).CallDeferred();

            var capturedCard = card;
            holder.Pressed += _ =>
            {
                OnCardClickedMethod?.Invoke(screen, [capturedCard]);
                if (SelectedCardsField?.GetValue(screen) is HashSet<CardModel> selectedSet)
                {
                    foreach (var vis in selectionVisuals)
                    {
                        bool isSelected = selectedSet.Contains(vis.Card);
                        if (GodotObject.IsInstanceValid(vis.Highlight))
                            vis.Highlight.Visible = isSelected;
                        if (GodotObject.IsInstanceValid(vis.CardNode) && GodotObject.IsInstanceValid(vis.CardNode.CardHighlight))
                        {
                            if (isSelected)
                            {
                                vis.CardNode.CardHighlight.Modulate = NCardHighlight.gold;
                                vis.CardNode.CardHighlight.AnimShow();
                            }
                            else
                            {
                                vis.CardNode.CardHighlight.AnimHide();
                            }
                        }
                    }
                }
            };
            holder.AltPressed += _ => ShowCardDetailMethod?.Invoke(screen, [capturedCard]);

            holders.Add(holder);
        }
    }
}
