using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Viridis.Characters;

namespace Viridis.Cultivate;

/// <summary>
/// 战斗界面左侧可展开/收起的盆栽栽培牌库抽屉：
/// - 左侧边缘停靠标签（显示图标、当前张数与展开/收起箭头）
/// - 点击向右平滑展开横排花盆卡片（卡牌插在双层陶土/苔金花盆土中，上方显示剩余回合/∞）
/// - 悬停单盆可查看完整卡牌说明，多于 4 张时支持横向滚动。
/// </summary>
public static class CultivatePileUI
{
    private const string UiArtRoot = "res://Viridis/images/ui";
    private const string PlaceholderCardArt = "res://Viridis/images/ui/cultivate_fallback.ctex";

    private const float DrawerHeight = 168f;
    private const float TabWidth = 62f;
    private const float TabHeight = 108f;
    private const float TabY = (DrawerHeight - TabHeight) * 0.5f;
    private const float ShelfLeftX = 58f;
    private const float SlotWidth = 104f;
    private const float SlotHeight = 148f;
    private const float SlotGap = 10f;
    private const float ShelfPadLeft = 32f;
    private const float ShelfPadRight = 14f;
    private const float EmptyShelfWidth = 220f;
    private const float MaxShelfWidth = 516f; // ~4 pots visible cleanly before horizontal scroll

    private static readonly Color InkColor = new("2f170d");
    private static readonly Color SpruceDark = new(0.067f, 0.180f, 0.169f, 0.94f);
    private static readonly Color ShelfBg = new(0.063f, 0.149f, 0.141f, 0.86f);
    private static readonly Color Parchment = new("edd6ae");
    private static readonly Color ParchmentDim = new("caa978");
    private static readonly Color GoldLight = new("f4d47a");
    private static readonly Color TerraDark = new("86341a");

    private static Texture2D? _pileIcon;
    private static Texture2D? _tabBg;
    private static Texture2D? _arrowRight;
    private static Texture2D? _arrowLeft;
    private static Texture2D? _timerIcon;
    private static Texture2D? _potBack;
    private static Texture2D? _potFront;
    private static Texture2D? _potPermBack;
    private static Texture2D? _potPermFront;
    private static Texture2D? _placeholderPortrait;

    private static Control? _root;
    private static Button? _tabButton;
    private static Label? _countLabel;
    private static Button? _chevronButton;
    private static TextureRect? _chevronIcon;
    private static Control? _drawerClip;
    private static Panel? _shelfPanel;
    private static ColorRect? _shelfLedge;
    private static ScrollContainer? _scroll;
    private static HBoxContainer? _potRow;
    private static Label? _emptyLabel;
    private static Tween? _drawerTween;
    private static Player? _player;
    private static bool _expanded;
    private static float _targetShelfWidth = EmptyShelfWidth;

    public static void Attach(NCombatUi combatUi, Player player)
    {
        try
        {
            _player = player;
            if (_root is not null && GodotObject.IsInstanceValid(_root))
            {
                ReadyHandUI.Attach(combatUi, player);
                Refresh(player);
                return;
            }

            BuildUi(combatUi);
            ReadyHandUI.Attach(combatUi, player);
            Refresh(player);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] CultivatePileUI.Attach failed: {e}");
        }
    }

    private static void EnsureAttached()
    {
        try
        {
            if (_root is not null && GodotObject.IsInstanceValid(_root))
                return;

            var hand = NPlayerHand.Instance;
            var tree = hand?.GetTree();
            if (tree is null)
                return;

            var combatUi = FindCombatUi(tree);
            if (combatUi is null)
                return;

            BuildUi(combatUi);
            if (_player is not null)
                ReadyHandUI.Attach(combatUi, _player);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] CultivatePileUI.EnsureAttached failed: {e}");
        }
    }

    private static void BuildUi(NCombatUi combatUi)
    {
        EnsureTextures();
        _expanded = false;

        // Docked to the left edge at ~58% screen height (aligned near Viridis's feet, cleanly above Energy Orb & Draw Pile)
        var root = new Control
        {
            Name = "ViridisCultivateDrawer",
            AnchorLeft = 0f,
            AnchorRight = 0f,
            AnchorTop = 0.58f,
            AnchorBottom = 0.58f,
            OffsetLeft = 0f,
            OffsetTop = -DrawerHeight * 0.5f,
            OffsetRight = ShelfLeftX + MaxShelfWidth + 32f,
            OffsetBottom = DrawerHeight * 0.5f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 12
        };

        // ---- Expandable Shelf Clip Container (sits right behind the docked tab edge) ----
        var drawerClip = new Control
        {
            Name = "DrawerClip",
            Position = new Vector2(ShelfLeftX, 0f),
            Size = new Vector2(0f, DrawerHeight),
            ClipContents = true,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            // 只放大展开后的抽屉内容，左侧停靠标签保持原尺寸。
            Scale = new Vector2(1.5f, 1.5f),
            PivotOffset = new Vector2(0f, DrawerHeight * 0.5f)
        };
        root.AddChild(drawerClip);

        var shelfStyle = new StyleBoxFlat
        {
            BgColor = ShelfBg,
            BorderColor = ParchmentDim,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomRight = 14,
            CornerRadiusBottomLeft = 14,
            ShadowColor = new Color(0f, 0f, 0f, 0.45f),
            ShadowSize = 6
        };

        var shelfPanel = new Panel
        {
            Name = "ShelfPanel",
            Position = Vector2.Zero,
            Size = new Vector2(EmptyShelfWidth, DrawerHeight),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        shelfPanel.AddThemeStyleboxOverride("panel", shelfStyle);
        drawerClip.AddChild(shelfPanel);

        // Warm wooden shelf ledge along the bottom of the pots
        var ledge = new ColorRect
        {
            Name = "ShelfLedge",
            Position = new Vector2(6f, DrawerHeight - 16f),
            Size = new Vector2(EmptyShelfWidth - 14f, 10f),
            Color = new Color(TerraDark.R, TerraDark.G, TerraDark.B, 0.85f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        shelfPanel.AddChild(ledge);

        var scroll = new ScrollContainer
        {
            Name = "PotScroll",
            Position = new Vector2(ShelfPadLeft, 8f),
            Size = new Vector2(EmptyShelfWidth - ShelfPadLeft - ShelfPadRight, DrawerHeight - 16f),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        shelfPanel.AddChild(scroll);

        var potRow = new HBoxContainer
        {
            Name = "PotRow",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        potRow.AddThemeConstantOverride("separation", (int)SlotGap);
        scroll.AddChild(potRow);

        var emptyLabel = new Label
        {
            Name = "EmptyLabel",
            Text = new LocString("card_keywords", "VIRIDIS_CULTIVATE_FUSION_PILE.empty").GetFormattedText(),
            Position = new Vector2(ShelfPadLeft, 0f),
            Size = new Vector2(EmptyShelfWidth - ShelfPadLeft - ShelfPadRight, DrawerHeight - 14f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = true
        };
        emptyLabel.AddThemeFontSizeOverride("font_size", 15);
        emptyLabel.AddThemeColorOverride("font_color", Parchment);
        emptyLabel.AddThemeColorOverride("font_outline_color", InkColor);
        emptyLabel.AddThemeConstantOverride("outline_size", 2);
        shelfPanel.AddChild(emptyLabel);

        // ---- Left-Edge Docked Tab Button ----
        var tabButton = CreateInvisibleButton("TabButton", new Vector2(0f, TabY), new Vector2(TabWidth, TabHeight));
        tabButton.ZIndex = 2;
        root.AddChild(tabButton);

        var tabBgRect = CreateTextureRect("TabBg", _tabBg, Vector2.Zero, new Vector2(TabWidth, TabHeight), TextureRect.StretchModeEnum.Scale);
        tabButton.AddChild(tabBgRect);

        var iconRect = CreateTextureRect("PileIcon", _pileIcon, new Vector2(8f, 14f), new Vector2(40f, 40f), TextureRect.StretchModeEnum.KeepAspectCentered);
        tabButton.AddChild(iconRect);

        var countStyle = new StyleBoxFlat
        {
            BgColor = SpruceDark,
            BorderColor = GoldLight,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 5,
            ContentMarginRight = 5,
            ContentMarginTop = 0,
            ContentMarginBottom = 0
        };
        var countBadge = new PanelContainer
        {
            Name = "CountBadge",
            Position = new Vector2(13f, 62f),
            CustomMinimumSize = new Vector2(30f, 22f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        countBadge.AddThemeStyleboxOverride("panel", countStyle);

        var countLabel = new Label
        {
            Text = "0",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        countLabel.AddThemeFontSizeOverride("font_size", 14);
        countLabel.AddThemeColorOverride("font_color", Parchment);
        countLabel.AddThemeColorOverride("font_outline_color", InkColor);
        countLabel.AddThemeConstantOverride("outline_size", 2);
        countBadge.AddChild(countLabel);
        tabButton.AddChild(countBadge);

        // ---- Expand / Collapse Chevron Handle ----
        var chevronButton = CreateInvisibleButton("ChevronButton", new Vector2(TabWidth - 2f, DrawerHeight * 0.5f - 18f), new Vector2(28f, 36f));
        chevronButton.ZIndex = 3;
        root.AddChild(chevronButton);

        var chevronIcon = CreateTextureRect("ChevronIcon", _arrowRight, new Vector2(3f, 7f), new Vector2(22f, 22f), TextureRect.StretchModeEnum.KeepAspectCentered);
        chevronButton.AddChild(chevronIcon);

        tabButton.Pressed += ToggleDrawer;
        chevronButton.Pressed += ToggleDrawer;
        tabButton.MouseEntered += () => ShowTabTips(tabButton);
        tabButton.MouseExited += () => NHoverTipSet.Remove(tabButton);

        combatUi.AddChild(root);

        _root = root;
        _tabButton = tabButton;
        _countLabel = countLabel;
        _chevronButton = chevronButton;
        _chevronIcon = chevronIcon;
        _drawerClip = drawerClip;
        _shelfPanel = shelfPanel;
        _shelfLedge = ledge;
        _scroll = scroll;
        _potRow = potRow;
        _emptyLabel = emptyLabel;
    }

    public static void Refresh(Player? player)
    {
        // 只有 Activate 可绑定本地玩家，远端栽培和战斗结束后的回调不能重新创建抽屉。
        if (_player is null || (player is not null && !ReferenceEquals(player, _player)))
            return;

        try
        {
            EnsureAttached();

            if (_root is null || !GodotObject.IsInstanceValid(_root))
                return;

            var targetPlayer = player ?? _player;
            var pending = targetPlayer?.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending ?? new List<Planting>();

            bool visible = targetPlayer?.Character is ViridisCharacter || pending.Count > 0;
            _root.Visible = visible;
            if (!visible)
                return;

            if (_countLabel is not null && GodotObject.IsInstanceValid(_countLabel))
                _countLabel.Text = pending.Count.ToString();

            var potList = pending.Where(p => !p.IsReady).ToList();
            bool hasReadyCards = pending.Any(p => p.IsReady && p.ReadyCard is not null);

            ReadyHandUI.Refresh(targetPlayer);
            RebuildPots(targetPlayer, potList, hasReadyCards: hasReadyCards);
            UpdateShelfWidth(potList.Count, animate: _expanded);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] CultivatePileUI.Refresh failed: {e}");
        }
    }

    public static void MarkPendingPlay(Planting planting) => ReadyHandUI.MarkPendingPlay(planting);

    public static void ReleasePendingPlay(Planting planting) => ReadyHandUI.ReleasePendingPlay(planting);

    public static void CancelActivePlay() => ReadyHandUI.CancelActivePlay();

    private static void RebuildPots(Player? player, List<Planting> pending, bool hasReadyCards = false)
    {
        if (_potRow is null || !GodotObject.IsInstanceValid(_potRow))
            return;

        foreach (var child in _potRow.GetChildren())
        {
            if (child is Control ctrl)
                NHoverTipSet.Remove(ctrl);
            child.QueueFree();
        }

        if (_emptyLabel is not null && GodotObject.IsInstanceValid(_emptyLabel))
        {
            _emptyLabel.Visible = pending.Count == 0;
            _emptyLabel.Text = new LocString(
                "card_keywords",
                hasReadyCards ? "VIRIDIS_CULTIVATE_FUSION_PILE.all_ready" : "VIRIDIS_CULTIVATE_FUSION_PILE.empty"
            ).GetFormattedText();
        }

        if (_scroll is not null && GodotObject.IsInstanceValid(_scroll))
            _scroll.Visible = pending.Count > 0;

        foreach (var p in pending)
            _potRow.AddChild(BuildPotSlot(player, p));
    }

    private static Control BuildPotSlot(Player? player, Planting p)
    {
        var slot = new Control
        {
            Name = "PotSlot",
            CustomMinimumSize = new Vector2(SlotWidth, SlotHeight),
            Size = new Vector2(SlotWidth, SlotHeight),
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };

        // 1. Top countdown pill (⏱ N or golden ∞)
        const float pillW = 54f;
        const float pillH = 24f;
        var pillStyle = new StyleBoxFlat
        {
            BgColor = SpruceDark,
            BorderColor = p.Permanent ? GoldLight : Parchment,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10
        };
        var pill = new Panel
        {
            Position = new Vector2((SlotWidth - pillW) * 0.5f, 0f),
            Size = new Vector2(pillW, pillH),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        pill.AddThemeStyleboxOverride("panel", pillStyle);
        slot.AddChild(pill);

        if (p.Permanent)
        {
            var inf = new Label
            {
                Text = "∞",
                Position = Vector2.Zero,
                Size = new Vector2(pillW, pillH),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            inf.AddThemeFontSizeOverride("font_size", 16);
            inf.AddThemeColorOverride("font_color", GoldLight);
            inf.AddThemeColorOverride("font_outline_color", InkColor);
            inf.AddThemeConstantOverride("outline_size", 2);
            pill.AddChild(inf);
        }
        else
        {
            var clockRect = CreateTextureRect("TimerIcon", _timerIcon, new Vector2(6f, 3f), new Vector2(18f, 18f), TextureRect.StretchModeEnum.KeepAspectCentered);
            pill.AddChild(clockRect);

            var turnsLbl = new Label
            {
                Text = Math.Max(0, p.TurnsLeft).ToString(),
                Position = new Vector2(24f, 0f),
                Size = new Vector2(pillW - 26f, pillH),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            turnsLbl.AddThemeFontSizeOverride("font_size", 14);
            turnsLbl.AddThemeColorOverride("font_color", Parchment);
            turnsLbl.AddThemeColorOverride("font_outline_color", InkColor);
            turnsLbl.AddThemeConstantOverride("outline_size", 2);
            pill.AddChild(turnsLbl);
        }

        // 2. Pot Back (soil rim behind the planted card)
        const float potW = 104f;
        const float potH = 68f;
        const float potY = 76f;
        var potBackTex = p.Permanent ? _potPermBack : _potBack;
        var potBackRect = CreateTextureRect("PotBack", potBackTex, new Vector2(0f, potY), new Vector2(potW, potH), TextureRect.StretchModeEnum.Scale);
        slot.AddChild(potBackRect);

        // 3. Mini Card Preview (tucked into the soil between PotBack and PotFront!)
        var canonical = ModelDb.GetByIdOrNull<CardModel>(p.SourceId);
        var miniCard = BuildMiniCardNode(canonical, p);
        slot.AddChild(miniCard);

        // 4. Pot Front (wraps across lower edge of mini card so it sits planted in the soil)
        var potFrontTex = p.Permanent ? _potPermFront : _potFront;
        var potFrontRect = CreateTextureRect("PotFront", potFrontTex, new Vector2(0f, potY), new Vector2(potW, potH), TextureRect.StretchModeEnum.Scale);
        potFrontRect.ZIndex = 2;
        slot.AddChild(potFrontRect);

        // 4b. 栽培产物将要获得的战斗内附魔：图标叠放在花盆上，鼠标移入显示附魔注释
        if (p.PendingEnchantment is { } pendingSpec && !p.Permanent)
            AddPendingEnchantmentBadge(slot, pendingSpec, potW, potY, potH);

        // 5. Hovering a pot shows the full card hover tip on the right
        slot.MouseEntered += () => ShowPotTip(slot, player, canonical, p);
        slot.MouseExited += () => NHoverTipSet.Remove(slot);

        return slot;
    }

    private static void AddPendingEnchantmentBadge(Control slot, PendingEnchantmentSpec spec, float potW, float potY, float potH)
    {
        try
        {
            var preview = spec.CreateMutableEnchantment();
            if (preview is null)
                return;

            const float badge = 30f;
            var badgePos = new Vector2(potW - badge * 0.55f, potY + potH * 0.5f - badge * 0.1f);

            var frameStyle = new StyleBoxFlat
            {
                BgColor = SpruceDark,
                BorderColor = GoldLight,
                BorderWidthLeft = 2,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
                CornerRadiusTopLeft = 7,
                CornerRadiusTopRight = 7,
                CornerRadiusBottomLeft = 7,
                CornerRadiusBottomRight = 7,
                ShadowColor = new Color(0f, 0f, 0f, 0.5f),
                ShadowSize = 3
            };
            var frame = new Panel
            {
                Name = "PotEnchantmentBadge",
                Position = badgePos,
                Size = new Vector2(badge, badge),
                ZIndex = 4,
                MouseFilter = Control.MouseFilterEnum.Stop,
                MouseDefaultCursorShape = Control.CursorShape.Help
            };
            frame.AddThemeStyleboxOverride("panel", frameStyle);

            var icon = preview.Icon;
            if (icon is not null)
            {
                var iconRect = new TextureRect
                {
                    Name = "Icon",
                    Texture = icon,
                    Position = new Vector2(3f, 3f),
                    Size = new Vector2(badge - 6f, badge - 6f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                frame.AddChild(iconRect);
            }

            if (preview.ShowAmount)
            {
                var amountLabel = new Label
                {
                    Text = preview.DisplayAmount.ToString(),
                    Position = new Vector2(0f, badge - 14f),
                    Size = new Vector2(badge - 2f, 14f),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                amountLabel.AddThemeFontSizeOverride("font_size", 11);
                amountLabel.AddThemeColorOverride("font_color", Parchment);
                amountLabel.AddThemeColorOverride("font_outline_color", InkColor);
                amountLabel.AddThemeConstantOverride("outline_size", 2);
                frame.AddChild(amountLabel);
            }

            frame.MouseEntered += () =>
            {
                try
                {
                    NHoverTipSet.Remove(slot);
                    NHoverTipSet.Remove(frame);
                    var tips = spec.CreateMutableEnchantment()?.HoverTips;
                    if (tips is null)
                        return;

                    var tipSet = NHoverTipSet.CreateAndShow(frame, tips, HoverTipAlignment.Right);
                    if (tipSet is not null && frame.IsInsideTree())
                        tipSet.SetAlignment(frame.GetGlobalRect(), HoverTipAlignment.Right);
                }
                catch (Exception e)
                {
                    Log.Error($"[Cultivate] enchantment badge tip failed: {e.Message}");
                }
            };
            frame.MouseExited += () => NHoverTipSet.Remove(frame);
            frame.TreeExiting += () => NHoverTipSet.Remove(frame);

            slot.AddChild(frame);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] AddPendingEnchantmentBadge failed: {e.Message}");
        }
    }

    private static Control BuildMiniCardNode(CardModel? canonical, Planting p)
    {
        const float cw = 76f;
        const float ch = 86f;
        const float cx = (SlotWidth - cw) * 0.5f;
        const float cy = 28f;

        var (hi, lo) = RarityPalette(p.SourceRarity);

        var cardFrame = new Panel
        {
            Name = "MiniCard",
            Position = new Vector2(cx, cy),
            Size = new Vector2(cw, ch),
            ClipContents = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 1
        };

        var frameStyle = new StyleBoxFlat
        {
            BgColor = lo,
            BorderColor = hi,
            BorderWidthLeft = p.SourceRarity == CardRarity.Ancient ? 0 : 2,
            BorderWidthTop = p.SourceRarity == CardRarity.Ancient ? 0 : 2,
            BorderWidthRight = p.SourceRarity == CardRarity.Ancient ? 0 : 2,
            BorderWidthBottom = p.SourceRarity == CardRarity.Ancient ? 0 : 2,
            CornerRadiusTopLeft = 7,
            CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5
        };
        cardFrame.AddThemeStyleboxOverride("panel", frameStyle);

        // Actual card portrait art
        Texture2D? portraitTex = null;
        try
        {
            portraitTex = canonical?.Portrait;
            if (portraitTex is null && !string.IsNullOrEmpty(canonical?.PortraitPath))
                portraitTex = GD.Load<Texture2D>(canonical.PortraitPath);
        }
        catch
        {
            portraitTex = null;
        }
        portraitTex ??= _placeholderPortrait;

        var portraitRect = CreateTextureRect(
            "Portrait",
            portraitTex,
            new Vector2(5f, 18f),
            new Vector2(cw - 10f, ch - 24f),
            TextureRect.StretchModeEnum.KeepAspectCovered);
        portraitRect.ClipContents = true;
        cardFrame.AddChild(portraitRect);

        // Title header strip
        var titleBg = new ColorRect
        {
            Position = new Vector2(3f, 3f),
            Size = new Vector2(cw - 6f, 15f),
            Color = SpruceDark,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        cardFrame.AddChild(titleBg);

        var titleLbl = new Label
        {
            Text = p.Title,
            Position = new Vector2(4f, 2f),
            Size = new Vector2((cw - 8f) * 1.5f, 16f * 1.5f),
            Scale = new Vector2(1f / 1.5f, 1f / 1.5f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 15);
        titleLbl.AddThemeColorOverride("font_color", p.Upgraded ? new Color("9ff584") : Parchment);
        titleLbl.AddThemeColorOverride("font_outline_color", InkColor);
        titleLbl.AddThemeConstantOverride("outline_size", 3);
        cardFrame.AddChild(titleLbl);

        // Ancient cards use a rainbow gradient frame instead of the flat green one.
        if (p.SourceRarity == CardRarity.Ancient)
        {
            cardFrame.AddChild(new GradientBorder
            {
                Position = Vector2.Zero,
                Size = new Vector2(cw, ch),
                MouseFilter = Control.MouseFilterEnum.Ignore
            });
        }

        return cardFrame;
    }

    /// <summary>Draws a thin rainbow border around an ancient mini card.</summary>
    private sealed partial class GradientBorder : Control
    {
        public override void _Draw()
        {
            const int segments = 64;
            float w = Size.X;
            float h = Size.Y;
            var corners = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(w, 0f),
                new Vector2(w, h),
                new Vector2(0f, h),
                new Vector2(0f, 0f)
            };

            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments;
                float t1 = (i + 1) / (float)segments;
                var p0 = PointOnPerimeter(corners, t0);
                var p1 = PointOnPerimeter(corners, t1);
                var color = Color.FromHsv(t0, 0.78f, 1f);
                DrawLine(p0, p1, color, 2.5f, true);
            }
        }

        private static Vector2 PointOnPerimeter(Vector2[] corners, float t)
        {
            float scaled = t * 4f;
            int side = Math.Min(3, (int)scaled);
            float local = scaled - side;
            return corners[side].Lerp(corners[side + 1], local);
        }
    }

    private static (Color Hi, Color Lo) RarityPalette(CardRarity rarity) => rarity switch
    {
        CardRarity.Uncommon => (new Color("58b2d4"), new Color("2a5f78")),
        CardRarity.Rare => (new Color("e8bc4c"), new Color("8c621b")),
        CardRarity.Ancient => (new Color("9ee07e"), new Color("356b3e")),
        CardRarity.Curse => (new Color("a874cc"), new Color("4d2863")),
        CardRarity.Status => (new Color("9aa3ad"), new Color("4c535c")),
        _ => (new Color("b6bcc2"), new Color("535a61"))
    };

    private static void UpdateShelfWidth(int potCount, bool animate)
    {
        if (_drawerClip is null || _shelfPanel is null || _shelfLedge is null || _scroll is null)
            return;

        float contentW = potCount <= 0
            ? EmptyShelfWidth
            : ShelfPadLeft + potCount * SlotWidth + Math.Max(0, potCount - 1) * SlotGap + ShelfPadRight;

        _targetShelfWidth = Math.Clamp(contentW, EmptyShelfWidth, MaxShelfWidth);

        _shelfPanel.Size = new Vector2(_targetShelfWidth, DrawerHeight);
        _shelfLedge.Size = new Vector2(_targetShelfWidth - 14f, 10f);
        _scroll.Size = new Vector2(_targetShelfWidth - ShelfPadLeft - ShelfPadRight, DrawerHeight - 16f);

        if (_emptyLabel is not null && GodotObject.IsInstanceValid(_emptyLabel))
            _emptyLabel.Size = new Vector2(_targetShelfWidth - ShelfPadLeft - ShelfPadRight, DrawerHeight - 14f);

        if (_expanded)
            AnimateDrawerWidth(_targetShelfWidth, animate);
    }

    private static void ToggleDrawer()
    {
        if (_drawerClip is null || !GodotObject.IsInstanceValid(_drawerClip))
            return;

        _expanded = !_expanded;

        if (_tabButton is not null && GodotObject.IsInstanceValid(_tabButton))
            NHoverTipSet.Remove(_tabButton);

        if (_chevronIcon is not null && GodotObject.IsInstanceValid(_chevronIcon))
            _chevronIcon.Texture = _expanded ? _arrowLeft : _arrowRight;

        if (_expanded)
        {
            _drawerClip.Visible = true;
            AnimateDrawerWidth(_targetShelfWidth, animate: true);
        }
        else
        {
            AnimateDrawerWidth(0f, animate: true, hideOnFinish: true);
        }
    }

    private static void AnimateDrawerWidth(float targetW, bool animate, bool hideOnFinish = false)
    {
        if (_drawerClip is null || !GodotObject.IsInstanceValid(_drawerClip))
            return;

        if (_drawerTween is not null && GodotObject.IsInstanceValid(_drawerTween))
            _drawerTween.Kill();

        if (!animate || !_drawerClip.IsInsideTree())
        {
            _drawerClip.Size = new Vector2(targetW, DrawerHeight);
            if (hideOnFinish)
                _drawerClip.Visible = false;
            return;
        }

        _drawerTween = _drawerClip.CreateTween();
        _drawerTween
            .TweenProperty(_drawerClip, "size:x", targetW, 0.20f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);

        if (hideOnFinish)
        {
            _drawerTween.TweenCallback(Callable.From(() =>
            {
                if (_drawerClip is not null && GodotObject.IsInstanceValid(_drawerClip) && !_expanded)
                    _drawerClip.Visible = false;
            }));
        }
    }

    private static void ShowTabTips(Control owner)
    {
        try
        {
            if (_expanded)
                return;

            NHoverTipSet.Remove(owner);
            NHoverTipSet.CreateAndShow(owner, [CultivateTips.Cultivate, CultivateTips.Harvest], HoverTipAlignment.Right);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ShowTabTips failed: {e.Message}");
        }
    }

    private static void ShowPotTip(Control slot, Player? player, CardModel? canonical, Planting p)
    {
        try
        {
            if (canonical is null || player is null)
                return;

            var display = player.RunState.CreateCard(canonical, player);
            if (p.Upgraded && display.IsUpgradable)
            {
                display.UpgradeInternal();
                display.FinalizeUpgradeInternal();
            }

            NHoverTipSet.Remove(slot);
            var tipSet = NHoverTipSet.CreateAndShow(slot, HoverTipFactory.FromCard(display, p.Upgraded), HoverTipAlignment.Right);
            if (tipSet is not null && slot.IsInsideTree())
                tipSet.SetAlignment(slot.GetGlobalRect(), HoverTipAlignment.Right);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ShowPotTip failed: {e.Message}");
        }
    }

    private static Button CreateInvisibleButton(string name, Vector2 pos, Vector2 size)
    {
        var empty = new StyleBoxEmpty();
        var btn = new Button
        {
            Name = name,
            Flat = true,
            Text = "",
            Position = pos,
            Size = size,
            CustomMinimumSize = size,
            FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.AddThemeStyleboxOverride("normal", empty);
        btn.AddThemeStyleboxOverride("hover", empty);
        btn.AddThemeStyleboxOverride("pressed", empty);
        btn.AddThemeStyleboxOverride("focus", empty);
        return btn;
    }

    private static TextureRect CreateTextureRect(
        string name,
        Texture2D? texture,
        Vector2 pos,
        Vector2 size,
        TextureRect.StretchModeEnum stretchMode)
    {
        var rect = new TextureRect
        {
            Name = name,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = stretchMode,
            CustomMinimumSize = Vector2.Zero,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        rect.Texture = texture;
        rect.Position = pos;
        rect.Size = size;
        return rect;
    }

    private static void EnsureTextures()
    {
        _pileIcon ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_pile.ctex");
        _tabBg ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_tab_bg.ctex");
        _arrowRight ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_arrow_right.ctex");
        _arrowLeft ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_arrow_left.ctex");
        _timerIcon ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_timer_icon.ctex");
        _potBack ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_pot_back.ctex");
        _potFront ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_pot_front.ctex");
        _potPermBack ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_pot_perm_back.ctex");
        _potPermFront ??= GD.Load<Texture2D>($"{UiArtRoot}/cultivate_pot_perm_front.ctex");
        _placeholderPortrait ??= GD.Load<Texture2D>(PlaceholderCardArt);
    }

    private static NCombatUi? FindCombatUi(SceneTree tree)
    {
        var hand = NPlayerHand.Instance;
        Node? cursor = hand;
        while (cursor is not null)
        {
            if (cursor is NCombatUi ui)
                return ui;
            cursor = cursor.GetParent();
        }

        foreach (var node in tree.Root.FindChildren("*", "", true, false))
        {
            if (node is NCombatUi ui)
                return ui;
        }

        return null;
    }

    public static void Reset()
    {
        try
        {
            ReadyHandUI.Reset();

            if (_root is not null && GodotObject.IsInstanceValid(_root))
            {
                // 战斗结束立即隐藏，避免 QueueFree 延迟一帧时残留在屏幕上。
                _root.Visible = false;
                _root.QueueFree();
            }

            if (_drawerTween is not null && GodotObject.IsInstanceValid(_drawerTween))
                _drawerTween.Kill();

            if (_tabButton is not null && GodotObject.IsInstanceValid(_tabButton))
                NHoverTipSet.Remove(_tabButton);

            if (_potRow is not null && GodotObject.IsInstanceValid(_potRow))
            {
                foreach (var child in _potRow.GetChildren())
                {
                    if (child is Control ctrl)
                        NHoverTipSet.Remove(ctrl);
                }
            }
        }
        catch
        {
            // UI may already be freed
        }
        finally
        {
            _root = null;
            _tabButton = null;
            _countLabel = null;
            _chevronButton = null;
            _chevronIcon = null;
            _drawerClip = null;
            _shelfPanel = null;
            _shelfLedge = null;
            _scroll = null;
            _potRow = null;
            _emptyLabel = null;
            _drawerTween = null;
            _player = null;
            _expanded = false;
        }
    }
}
