using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using Viridis.Hype;

namespace Viridis.Cultivate;

/// <summary>
/// 待收获「第二手牌区」控制器。
/// 直接复用游戏原生的 NHandCardHolder 与 NMouseCardPlay 场景（不使用自定义 Control 子类重写 _Process/_Input），
/// 通过 SceneTree.ProcessFrame 信号驱动定时刷新、呼吸光效与「加入手牌」提示条。
/// </summary>
public static class ReadyHandUI
{
    private const float RestScale = 0.50f;
    private const float HoverScale = 0.78f;
    private const float HoverLiftY = -14f;
    private const float NeighborPush1 = 36f;
    private const float NeighborPush2 = 15f;
    private const float PlayEnterDistancePx = 72f;
    private const float LeaveOriginDistancePx = 60f;
    private const float CancelReturnDistancePx = 42f;
    private const float CancelTopEdgePx = 20f;
    private const ulong RefreshIntervalMs = 120;

    private static readonly Color GoldLight = new("f4d47a");
    private static readonly Color InkColor = new("2f170d");
    private static readonly Color BannerBg = new(0.067f, 0.180f, 0.169f, 0.94f);
    private static readonly Color BannerFullBorder = new("d95b5b");
    private static readonly Color ReadyGlowColor = new(0.68f, 0.96f, 0.76f, 0.30f);
    private static readonly Color GrowingGlowColor = new(0.78f, 0.16f, 0.20f, 0.38f);

    private sealed class Entry
    {
        public required Planting Planting;
        public required CardModel Card;
        public required NHandCardHolder Holder;
        public Panel? Glow;
        public required float PhaseOffset;
        public bool Hovered;
        public bool IsGrowing;
        public NCard? CardNode;
        public Label? Countdown;
    }

    private static NCombatUi? _combatUi;
    private static Control? _container;
    private static Control? _previewLayer;
    private static Texture2D? _timerIcon;
    private static PanelContainer? _dropBanner;
    private static Label? _dropBannerLabel;
    private static StyleBoxFlat? _dropBannerStyle;
    private static SceneTree? _tree;
    private static Player? _player;
    private static readonly List<Entry> _entries = new();
    private static readonly List<Entry> _growing = new();
    private static int _lastCombinedCount = -1;
    private static readonly HashSet<Planting> _pendingPlay = new();

    private static NMouseCardPlay? _activePlay;
    private static Entry? _activeEntry;
    private static Vector2 _dragStartPos;
    private static bool _hasLeftOriginOnce;
    private static bool _dragCardPlayable;
    private static bool _explicitCancel;
    private static bool _dropToHandCommitted;
    private static bool _unplayableReleased;
    private static bool _handFullFeedback;
    private static bool _reparenting;
    private static bool _frameHooked;
    private static bool _lastOverlayOpen;
    private static ulong _lastRefreshMs;

    private static CardModel? _draggingExtra;

    internal static bool IsDragging(CardModel card) => ReferenceEquals(card, _draggingExtra);

    internal static NHandCardHolder? OriginalHolder(CardModel card) =>
        ReadyExtraHand.OriginalHolder(card) ?? _entries.FirstOrDefault(e => ReferenceEquals(e.Card, card))?.Holder;

    // RitsuLib owns the holder, queue and cancellation. Only intercept dragging
    // into the normal hand, which is a harvest action rather than a card play.
    internal static void TrackExtraDrag(NMouseCardPlay play)
    {
        if (play.Holder?.CardModel is not { } card || !ReadyExtraHand.Contains(card)
            || !CultivateSystem.TryFindReadyPlanting(card.Owner, card, out var planting))
            return;

        var owner = card.Owner;
        _draggingExtra = card;
        _activePlay = play;
        _dragStartPos = play.GetViewport().GetMousePosition();
        _hasLeftOriginOnce = _explicitCancel = _dropToHandCommitted = _handFullFeedback = _unplayableReleased = false;
        _dragCardPlayable = card.CanPlay(out _, out _);
        play.Finished += success =>
        {
            if (!IsActivePlay(play))
                return;
            var drop = !success && !_explicitCancel && _dropToHandCommitted;
            _draggingExtra = null;
            _activePlay = null;
            HideDropBanner();
            // Let the framework restore the cancelled holder before moving the card.
            if (drop)
                Callable.From(() =>
                {
                    if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.PlayerActionsDisabled
                        && owner.Creature?.CombatState?.CurrentSide == CombatSide.Player
                        && ReadyExtraHand.Contains(card) && ReferenceEquals(planting.ReadyCard, card))
                        CultivateSystem.TryEnqueueReadyCardHarvestToHand(owner, planting);
                }).CallDeferred();
        };
    }

    public static bool InCardPlay => _activePlay is not null && GodotObject.IsInstanceValid(_activePlay);

    internal static CardModel? HeldCard => InCardPlay && GodotObject.IsInstanceValid(_activePlay!.Holder)
        ? _activePlay.Holder.CardModel : null;

    public static bool IsActivePlay(NMouseCardPlay play) =>
        _activePlay is not null && ReferenceEquals(_activePlay, play);

    internal static Vector2? GetDiscardOrigin(CardModel card)
    {
        var holder = _entries.FirstOrDefault(e => ReferenceEquals(e.Card, card))?.Holder;
        return holder is not null && GodotObject.IsInstanceValid(holder) && holder.IsVisibleInTree()
            ? holder.GlobalPosition : null;
    }

    internal static void FlyToDiscard(CardModel card, Vector2 origin)
    {
        if (_combatUi is null || !GodotObject.IsInstanceValid(_combatUi) || !_combatUi.IsInsideTree())
            return;

        // A refresh can free the original holder while the flight is still running.
        NCard? visual = null;
        try
        {
            // NCard is pooled. The game does not reset ZIndex or MouseFilter on reuse.
            var vfx = card.Owner.Creature.GetVfxContainer();
            if (vfx is null || !GodotObject.IsInstanceValid(vfx) || !vfx.IsInsideTree())
                return;
            visual = NCard.Create(card, ModelVisibility.Visible);
            if (visual is null)
                return;
            vfx.AddChild(visual);
            visual.UpdateVisuals(PileType.Discard, CardPreviewMode.Normal);
            visual.GlobalPosition = origin;
            visual.Scale = Vector2.One * RestScale;
            var flight = MegaCrit.Sts2.Core.Nodes.Vfx.NCardFlyVfx.Create(
                visual, PileType.Discard, true, card.Owner.Character.TrailPath);
            if (flight is null)
                return;
            vfx.AddChild(flight);
            visual = null; // The native flight frees its card.
            var holder = _entries.FirstOrDefault(e => ReferenceEquals(e.Card, card))?.Holder;
            if (holder is not null && GodotObject.IsInstanceValid(holder))
                holder.Hide();
        }
        catch (Exception ex)
        {
            Log.Warn($"[Cultivate] discard animation skipped: {ex.Message}");
        }
        finally
        {
            visual?.QueueFree();
        }
    }

    public static bool IsReadyHolder(NCardHolder? holder) =>
        holder is not null && _entries.Any(e => ReferenceEquals(e.Holder, holder));

    private static bool HasOpenOverlay() => CultivateFanUI.IsUiBlocked(_container);

    public static void Attach(NCombatUi combatUi, Player player)
    {
        try
        {
            _player = player;
            if (_container is not null && GodotObject.IsInstanceValid(_container) && ReferenceEquals(_combatUi, combatUi))
            {
                Refresh(player);
                return;
            }

            if (_container is not null && GodotObject.IsInstanceValid(_container))
                Reset();

            _combatUi = combatUi;
            _player = player;

            var container = new Control
            {
                Name = "ViridisReadyHand",
                AnchorLeft = 0f,
                AnchorTop = 0f,
                AnchorRight = 1f,
                AnchorBottom = 1f,
                OffsetLeft = 0f,
                OffsetTop = 0f,
                OffsetRight = 0f,
                OffsetBottom = 0f,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 0
            };
            combatUi.AddChild(container);
            _container = container;

            CreateDropBanner(combatUi);
            HookProcessFrame(combatUi.GetTree());
            Refresh(player);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ReadyHandUI.Attach failed: {e}");
        }
    }

    private static void CreateDropBanner(NCombatUi combatUi)
    {
        var style = new StyleBoxFlat
        {
            BgColor = BannerBg,
            BorderColor = GoldLight,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 20,
            ContentMarginRight = 20,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
            ShadowColor = new Color(0f, 0f, 0f, 0.45f),
            ShadowSize = 6
        };

        var banner = new PanelContainer
        {
            Name = "DropToHandBanner",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            ZAsRelative = false,
            ZIndex = 160
        };
        banner.AddThemeStyleboxOverride("panel", style);

        var label = new Label
        {
            Text = GetDropBannerText(handFull: false),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", 22);
        label.AddThemeColorOverride("font_color", GoldLight);
        label.AddThemeColorOverride("font_outline_color", InkColor);
        label.AddThemeConstantOverride("outline_size", 3);
        banner.AddChild(label);

        combatUi.AddChild(banner);

        _dropBanner = banner;
        _dropBannerLabel = label;
        _dropBannerStyle = style;
    }

    private static string GetDropBannerText(bool handFull)
    {
        string key = handFull
            ? "VIRIDIS_CULTIVATE_FUSION_READY.hand_full"
            : CultivateSystem.IsHarvestBlocked(_player)
                ? "VIRIDIS_CULTIVATE_FUSION_READY.harvest_blocked"
                : "VIRIDIS_CULTIVATE_FUSION_READY.drop_to_hand";
        try
        {
            return new LocString("card_keywords", key).GetFormattedText();
        }
        catch
        {
            return handFull
                ? "手牌已满"
                : CultivateSystem.IsHarvestBlocked(_player)
                    ? "无法收获"
                    : "加入手牌";
        }
    }

    public static void Refresh(Player? player)
    {
        try
        {
            // Only Activate binds the local player. Ignore remote and post-combat callbacks.
            if (_player is not { } targetPlayer || (player is not null && !ReferenceEquals(player, targetPlayer)))
                return;

            if (_container is null || !GodotObject.IsInstanceValid(_container))
            {
                // A replaced combat scene may have freed the previous hand before refresh.
                if (MegaCrit.Sts2.Core.Nodes.Rooms.NCombatRoom.Instance?.Ui is { } ui
                    && GodotObject.IsInstanceValid(ui) && ui.IsInsideTree())
                {
                    Reset();
                    Attach(ui, targetPlayer);
                }
                return;
            }

            var pending = targetPlayer.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending ?? new List<Planting>();
            var readyList = pending
                .Where(p => p.IsReady && p.ReadyCard is not null && !ReadyExtraHand.Contains(p.ReadyCard) && !_pendingPlay.Contains(p))
                .ToList();

            if (_combatUi is not null)
                CultivateFanUI.Sync(_combatUi, targetPlayer, pending);

            // 1. 移除已不在待收获列表中的 holder（正在拖拽中的条目由 OnCardPlayFinished 处理）
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var entry = _entries[i];
                if (ReferenceEquals(entry, _activeEntry))
                    continue;

                if (!readyList.Any(p => ReferenceEquals(p, entry.Planting) && ReferenceEquals(p.ReadyCard, entry.Card)))
                {
                    DisposeEntry(entry);
                    _entries.RemoveAt(i);
                }
            }

            // 2. 按 readyList 顺序复用已有条目或创建原生 NHandCardHolder
            var reordered = new List<Entry>(readyList.Count);
            for (int i = 0; i < readyList.Count; i++)
            {
                var p = readyList[i];
                var existing = _entries.FirstOrDefault(e =>
                    ReferenceEquals(e.Planting, p) && ReferenceEquals(e.Card, p.ReadyCard));
                if (existing is not null)
                {
                    existing.Holder.UpdateCard();
                    reordered.Add(existing);
                }
                else
                {
                    var created = CreateEntry(p, p.ReadyCard!, i * 1.15f);
                    if (created is not null)
                        reordered.Add(created);
                }
            }

            // 保留不在 readyList 中但正在拖拽的 _activeEntry 引用，避免泄漏
            if (_activeEntry is not null && !reordered.Contains(_activeEntry))
                reordered.Add(_activeEntry);

            _entries.Clear();
            _entries.AddRange(reordered);

            _container.Visible = _entries.Count > 0;
            RefreshLayout();
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ReadyHandUI.Refresh failed: {e}");
        }
    }

    private static void RefreshGrowing(Player targetPlayer, List<Planting> pending)
    {
        var combined = new List<Planting>();
        foreach (var p in pending)
        {
            if (p.IsReady && p.ReadyCard is null)
                continue;
            combined.Add(p);
        }

        var layer = EnsurePreviewLayer();
        if (layer is null)
            return;

        var growing = new List<(Planting Planting, int Index)>();
        for (int i = 0; i < combined.Count; i++)
        {
            if (!combined[i].IsReady)
                growing.Add((combined[i], i));
        }

        for (int i = _growing.Count - 1; i >= 0; i--)
        {
            var entry = _growing[i];
            if (growing.Any(x => ReferenceEquals(x.Planting, entry.Planting)))
                continue;
            DisposeEntry(entry);
            _growing.RemoveAt(i);
        }

        foreach (var (planting, _) in growing)
        {
            var entry = _growing.FirstOrDefault(e => ReferenceEquals(e.Planting, planting));
            if (entry is null)
            {
                var display = CultivateSystem.CreateDisplayCard(targetPlayer, planting);
                if (display is null)
                    continue;
                entry = CreateGrowingEntry(planting, display);
                if (entry is null)
                    continue;
                _growing.Add(entry);
            }
            else
            {
                SuppressHandHighlight(entry.CardNode);
            }

            if (entry.Countdown is not null && GodotObject.IsInstanceValid(entry.Countdown))
                entry.Countdown.Text = planting.Permanent ? "∞" : Math.Max(0, planting.TurnsLeft).ToString();
        }

        bool fallbackContainer = layer.GetParent() == _container;
        foreach (var (planting, index) in growing)
        {
            var entry = _growing.FirstOrDefault(e => ReferenceEquals(e.Planting, planting));
            if (entry is null || !GodotObject.IsInstanceValid(entry.Holder))
                continue;
            var row = fallbackContainer
                ? ReadyExtraHand.RowGlobalTransform(targetPlayer, index, combined.Count)
                : ReadyExtraHand.RowTransform(targetPlayer, index, combined.Count);
            entry.Holder.Position = row.Position;
            entry.Holder.SetScaleInstantly(row.Scale);
            entry.Holder.SetAngleInstantly(row.Rotation);
        }

        layer.Visible = _growing.Count > 0;
        if (combined.Count != _lastCombinedCount)
        {
            _lastCombinedCount = combined.Count;
            ReadyExtraHand.RefreshLayout();
        }

        if (_previewLayer is { } previewLayer && GodotObject.IsInstanceValid(previewLayer)
            && previewLayer.GetParent() is { } parent && parent == ReadyExtraHand.Local
            && ReadyExtraHand.CardLayer is { } cardLayer && cardLayer.GetParent() == parent
            && previewLayer.GetIndex() > cardLayer.GetIndex())
        {
            parent.MoveChild(previewLayer, cardLayer.GetIndex());
        }
    }

    private static Control? EnsurePreviewLayer()
    {
        var local = ReadyExtraHand.Local;
        var desiredParent = local ?? _container;
        if (desiredParent is null || !GodotObject.IsInstanceValid(desiredParent))
            return null;

        if (_previewLayer is { } existing && GodotObject.IsInstanceValid(existing))
        {
            if (existing.GetParent() == desiredParent)
                return existing;

            // The container appeared/disappeared; rebuild previews in the new
            // coordinate space instead of carrying stale global positions over.
            foreach (var entry in _growing)
                DisposeEntry(entry);
            _growing.Clear();
            _lastCombinedCount = -1;
            existing.QueueFree();
            _previewLayer = null;
        }

        var layer = new Control
        {
            Name = "ViridisGrowingPreviews",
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
        desiredParent.AddChild(layer);
        _previewLayer = layer;

        if (desiredParent == local)
        {
            if (ReadyExtraHand.CardLayer is { } cardLayer && cardLayer.GetParent() == local
                && layer.GetIndex() > cardLayer.GetIndex())
            {
                local.MoveChild(layer, cardLayer.GetIndex());
            }
            else if (local.GetChildCount() > 1)
            {
                local.MoveChild(layer, 0);
            }
        }
        else if (desiredParent == _container)
        {
            _container.MoveChild(layer, 0);
        }
        return layer;
    }

    private static Entry? CreateGrowingEntry(Planting planting, CardModel card)
    {
        if (_previewLayer is null || !GodotObject.IsInstanceValid(_previewLayer))
            return null;

        var hand = NPlayerHand.Instance;
        if (hand is null || !GodotObject.IsInstanceValid(hand))
            return null;

        var cardNode = NCard.Create(card, ModelVisibility.Visible);
        if (cardNode is null)
            return null;

        var holder = NHandCardHolder.Create(cardNode, hand);
        if (holder is null)
        {
            cardNode.QueueFree();
            return null;
        }

        holder.SetScaleInstantly(new Vector2(RestScale, RestScale));
        holder.SetAngleInstantly(0f);
        holder.Position = Vector2.Zero;
        _previewLayer.AddChild(holder);
        holder.SetClickable(true);
        holder.SetIndexLabel(-1);
        holder.UpdateCard();
        SuppressHandHighlight(cardNode);

        // A dark-red aura marks a card that is still counting down; the card
        // itself stays fully readable.
        var glowStyle = new StyleBoxFlat
        {
            BgColor = new Color(GrowingGlowColor.R, GrowingGlowColor.G, GrowingGlowColor.B, 0.04f),
            BorderColor = new Color(0.90f, 0.25f, 0.28f, 0.58f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 18,
            CornerRadiusTopRight = 18,
            CornerRadiusBottomLeft = 18,
            CornerRadiusBottomRight = 18,
            ShadowColor = GrowingGlowColor,
            ShadowSize = 14
        };
        var glow = new Panel
        {
            Name = "GrowingGlow",
            Position = new Vector2(-156f, -217f),
            Size = new Vector2(312f, 434f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = -1
        };
        glow.AddThemeStyleboxOverride("panel", glowStyle);
        holder.AddChild(glow);
        holder.MoveChild(glow, 0);

        _timerIcon ??= GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_timer_icon.ctex");
        var countdownBox = new HBoxContainer
        {
            Name = "CountdownBox",
            Position = new Vector2(-100f, -278f),
            Size = new Vector2(200f, 52f),
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        countdownBox.AddThemeConstantOverride("separation", 4);
        var clock = new TextureRect
        {
            Name = "Clock",
            Texture = _timerIcon,
            CustomMinimumSize = new Vector2(34f, 34f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var countdown = new Label
        {
            Name = "Countdown",
            Text = planting.Permanent ? "∞" : Math.Max(0, planting.TurnsLeft).ToString(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        countdown.AddThemeFontSizeOverride("font_size", 34);
        countdown.AddThemeColorOverride("font_color", GoldLight);
        countdown.AddThemeColorOverride("font_outline_color", InkColor);
        countdown.AddThemeConstantOverride("outline_size", 6);
        countdownBox.AddChild(clock);
        countdownBox.AddChild(countdown);
        holder.AddChild(countdownBox);

        return new Entry
        {
            Planting = planting,
            Card = card,
            Holder = holder,
            Glow = glow,
            PhaseOffset = 0f,
            IsGrowing = true,
            CardNode = cardNode,
            Countdown = countdown
        };
    }

    private static void SuppressHandHighlight(NCard? cardNode)
    {
        if (cardNode is null || !GodotObject.IsInstanceValid(cardNode))
            return;
        var highlight = cardNode.CardHighlight;
        if (highlight is null || !GodotObject.IsInstanceValid(highlight))
            return;
        highlight.AnimHideInstantly();
        highlight.Visible = false;
    }

    internal static void RefreshCardPreviews()
    {
        foreach (var entry in _entries)
            RefreshEntryPreview(entry, false);
        foreach (var entry in _growing)
            RefreshEntryPreview(entry, true);
    }

    private static void RefreshEntryPreview(Entry entry, bool suppressHandGlow)
    {
        if (entry.Holder is null || !GodotObject.IsInstanceValid(entry.Holder))
            return;
        var node = entry.Holder.CardNode;
        if (node is null || !GodotObject.IsInstanceValid(node))
            return;

        node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
        if (suppressHandGlow)
            SuppressHandHighlight(node);
        else
            HypeCardPreview.SyncBadge(entry.Holder);
    }

    private static Entry? CreateEntry(Planting planting, CardModel card, float phaseOffset)
    {
        if (_container is null || !GodotObject.IsInstanceValid(_container))
            return null;

        var hand = NPlayerHand.Instance;
        if (hand is null || !GodotObject.IsInstanceValid(hand))
            return null;

        var cardNode = NCard.Create(card, ModelVisibility.Visible);
        if (cardNode is null)
            return null;

        var holder = NHandCardHolder.Create(cardNode, hand);
        if (holder is null)
        {
            cardNode.QueueFree();
            return null;
        }

        // 在 NHandCardHolder 内、NCard 背面加一层柔和的浅绿呼吸光晕，随 holder 缩放旋转。
        var glowStyle = new StyleBoxFlat
        {
            BgColor = new Color(ReadyGlowColor.R, ReadyGlowColor.G, ReadyGlowColor.B, 0.05f),
            BorderColor = new Color(0.76f, 0.98f, 0.82f, 0.28f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 18,
            CornerRadiusTopRight = 18,
            CornerRadiusBottomLeft = 18,
            CornerRadiusBottomRight = 18,
            ShadowColor = ReadyGlowColor,
            ShadowSize = 14
        };
        var glow = new Panel
        {
            Name = "ReadyGlow",
            Position = new Vector2(-156f, -217f),
            Size = new Vector2(312f, 434f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = -1
        };
        glow.AddThemeStyleboxOverride("panel", glowStyle);
        holder.AddChild(glow);
        holder.MoveChild(glow, 0);

        holder.SetScaleInstantly(new Vector2(RestScale, RestScale));
        holder.SetAngleInstantly(0f);
        holder.Position = ComputeBasePosition(0, 1);

        _container.AddChild(holder);
        holder.SetClickable(true);
        holder.SetIndexLabel(-1);
        holder.UpdateCard();
        CultivateFanUI.MarkReady(holder);
        HypeCardPreview.SyncBadge(holder);

        var entry = new Entry
        {
            Planting = planting,
            Card = card,
            Holder = holder,
            Glow = glow,
            PhaseOffset = phaseOffset
        };

        holder.HolderFocused += h => OnHolderHover(entry, true);
        holder.HolderUnfocused += h => OnHolderHover(entry, false);
        // NHandCardHolder 覆写了 OnMousePressed 仅发射 HolderMouseClicked，同时保留 Pressed 兼容手柄/键盘触发。
        holder.HolderMouseClicked += h => OnHolderPressed(entry);
        holder.Pressed += h => OnHolderPressed(entry);

        return entry;
    }

    private static void DisposeEntry(Entry entry)
    {
        try
        {
            if (GodotObject.IsInstanceValid(entry.Holder))
            {
                NHoverTipSet.Remove(entry.Holder);
                entry.Holder.Clear();
                entry.Holder.QueueFree();
            }
        }
        catch
        {
            // Node may already be tearing down
        }
    }

    private static Vector2 ComputeBasePosition(int index, int count)
    {
        var vpSize = _container is not null && GodotObject.IsInstanceValid(_container) && _container.IsInsideTree()
            ? _container.GetViewport().GetVisibleRect().Size
            : new Vector2(1920f, 1080f);

        float baseX = Mathf.Clamp(vpSize.X * 0.115f, 150f, 245f);
        float baseY = Mathf.Clamp(vpSize.Y * 0.305f, 255f, 340f);

        float step = count switch
        {
            <= 1 => 0f,
            <= 3 => 148f,
            4 => 118f,
            5 => 102f,
            _ => Math.Clamp(500f / (count - 1), 64f, 102f)
        };

        return new Vector2(baseX + index * step, baseY);
    }

    private static void RefreshLayout()
    {
        if (_reparenting || _container is null || !GodotObject.IsInstanceValid(_container))
            return;

        // 参与排布的静止卡牌（不含正在被拖拽到 _combatUi 的牌）
        var resting = _entries.Where(e => !ReferenceEquals(e, _activeEntry) && GodotObject.IsInstanceValid(e.Holder)).ToList();
        bool overlayOpen = HasOpenOverlay();
        if (overlayOpen)
        {
            foreach (var e in resting)
            {
                e.Hovered = false;
                NHoverTipSet.Remove(e.Holder);
            }
        }
        int hoveredIdx = overlayOpen ? -1 : resting.FindIndex(e => e.Hovered);
        bool dragging = InCardPlay;

        for (int i = 0; i < resting.Count; i++)
        {
            var entry = resting[i];
            var holder = entry.Holder;

            // 从左到右排列子节点，使右侧卡牌自然覆盖左侧卡牌边缘。
            if (holder.GetParent() == _container)
                _container.MoveChild(holder, i);

            var pos = ComputeBasePosition(i, resting.Count);
            bool edge = ReadyExtraHand.IsCrowdedEdge(i, resting.Count);
            float scale = edge ? RestScale : 0.56f;
            bool isHoveredCard = false;

            if (!dragging && !overlayOpen && hoveredIdx >= 0)
            {
                int dist = i - hoveredIdx;
                if (dist == 0)
                {
                    pos.Y += HoverLiftY;
                    if (!edge) scale = HoverScale;
                    isHoveredCard = true;
                }
                else if (Math.Abs(dist) == 1)
                {
                    pos.X += Math.Sign(dist) * NeighborPush1;
                }
                else if (Math.Abs(dist) == 2)
                {
                    pos.X += Math.Sign(dist) * NeighborPush2;
                }
            }

            if (isHoveredCard)
            {
                holder.ZAsRelative = false;
                holder.ZIndex = 120;
            }
            else
            {
                holder.ZAsRelative = true;
                holder.ZIndex = 0;
            }
            holder.SetTargetPosition(pos);
            holder.SetTargetScale(new Vector2(scale, scale));
            holder.SetTargetAngle(0f);

            // 拖拽某张待收获牌或存在弹窗时禁用其他待收获牌点击，避免重入或穿透。
            if (holder.Hitbox is not null && GodotObject.IsInstanceValid(holder.Hitbox))
                holder.Hitbox.MouseFilter = (dragging || overlayOpen) ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        }
    }

    private static void OnHolderHover(Entry entry, bool hovered)
    {
        if (HasOpenOverlay())
        {
            entry.Hovered = false;
            if (GodotObject.IsInstanceValid(entry.Holder))
                NHoverTipSet.Remove(entry.Holder);
            RefreshLayout();
            return;
        }

        if (ReferenceEquals(entry, _activeEntry) || InCardPlay)
        {
            if (!hovered && GodotObject.IsInstanceValid(entry.Holder))
                NHoverTipSet.Remove(entry.Holder);
            return;
        }

        entry.Hovered = hovered;
        RefreshLayout();
    }

    private static void OnHolderPressed(Entry entry)
    {
        try
        {
            if (InCardPlay || _combatUi is null || !GodotObject.IsInstanceValid(_combatUi) || _player is null)
                return;

            if (!GodotObject.IsInstanceValid(entry.Holder))
                return;

            if (!CombatManager.Instance.IsInProgress
                || CombatManager.Instance.PlayerActionsDisabled
                || CombatManager.Instance.IsEnemyTurnStarted
                || CombatManager.Instance.EndingPlayerTurnPhaseOne
                || CombatManager.Instance.EndingPlayerTurnPhaseTwo
                || _player.Creature?.CombatState?.CurrentSide != CombatSide.Player
                || NOverlayStack.Instance is { ScreenCount: > 0 }
                || NTargetManager.Instance.IsInSelection)
            {
                return;
            }

            if (NPlayerHand.Instance is { } hand && (hand.InCardPlay || hand.CurrentMode != NPlayerHand.Mode.Play))
                return;

            var vp = _combatUi.GetViewport();
            _dragStartPos = vp.GetMousePosition();
            _hasLeftOriginOnce = false;
            _dragCardPlayable = entry.Card.CanPlay(out _, out _);
            _explicitCancel = false;
            _dropToHandCommitted = false;
            _unplayableReleased = false;
            _handFullFeedback = false;
            entry.Hovered = false;

            NHoverTipSet.Remove(entry.Holder);
            CultivateSystem.RegisterReadyCardForCombat(_player, entry.Card);

            _activeEntry = entry;
            _reparenting = true;
            try
            {
                entry.Holder.Reparent(_combatUi, keepGlobalTransform: true);
            }
            finally
            {
                _reparenting = false;
            }
            entry.Holder.ZAsRelative = false;
            entry.Holder.ZIndex = 150;
            entry.Holder.BeginDrag();

            var cardPlay = NMouseCardPlay.Create(entry.Holder, new StringName("ui_cancel"), wasStartedWithShortcut: false);
            if (cardPlay is null)
            {
                _activeEntry = null;
                entry.Holder.CancelDrag();
                if (_container is not null && GodotObject.IsInstanceValid(_container))
                {
                    _reparenting = true;
                    try
                    {
                        entry.Holder.Reparent(_container, keepGlobalTransform: true);
                    }
                    finally
                    {
                        _reparenting = false;
                    }
                }
                RefreshLayout();
                return;
            }

            _activePlay = cardPlay;
            _combatUi.AddChild(cardPlay);
            cardPlay.Finished += played => OnCardPlayFinished(entry, played);
            cardPlay.Start();

            RefreshLayout();
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ReadyHandUI.OnHolderPressed failed: {e}");
            CancelActivePlay();
        }
    }

    private static bool CanAddToHand()
    {
        if (CultivateSystem.IsHarvestBlocked(_player))
            return false;

        var hand = _player?.PlayerCombatState?.Hand;
        return hand is not null && hand.Cards.Count < CardPile.MaxCardsInHand;
    }

    private static bool IsMouseInHandDropZone(Vector2 mousePos, Vector2 vpSize)
    {
        float threshold = _draggingExtra is null ? vpSize.Y * 0.74f
            : Math.Max(vpSize.Y - 202f, _dragStartPos.Y + LeaveOriginDistancePx);
        return mousePos.Y >= threshold
            && mousePos.X >= vpSize.X * 0.14f
            && mousePos.X <= vpSize.X * 0.86f;
    }

    private static bool IsCurrentMouseInHandDropZone()
    {
        if (_combatUi is null || !GodotObject.IsInstanceValid(_combatUi) || !_combatUi.IsInsideTree())
            return false;

        var vp = _combatUi.GetViewport();
        return IsMouseInHandDropZone(vp.GetMousePosition(), vp.GetVisibleRect().Size);
    }

    public static bool OnActivePlayInput(NMouseCardPlay play, InputEvent inputEvent)
    {
        if (inputEvent is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right && mb.IsPressed())
            {
                _explicitCancel = true;
                return true;
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                var vp = play.GetViewport();
                if (vp is null)
                    return true;

                var mousePos = vp.GetMousePosition();
                var vpSize = vp.GetVisibleRect().Size;
                if (mousePos.DistanceTo(_dragStartPos) >= LeaveOriginDistancePx)
                    _hasLeftOriginOnce = true;

                if (IsMouseInHandDropZone(mousePos, vpSize))
                {
                    if (_draggingExtra is not null && !_hasLeftOriginOnce)
                        return true;
                    if (mb.IsReleased() || (mb.IsPressed() && _hasLeftOriginOnce))
                    {
                        if (CanAddToHand())
                        {
                            _dropToHandCommitted = true;
                            play.CancelPlayCard();
                            vp.SetInputAsHandled();
                            return false;
                        }
                        else
                        {
                            _explicitCancel = true;
                            _handFullFeedback = true;
                            play.CancelPlayCard();
                            vp.SetInputAsHandled();
                            return false;
                        }
                    }
                }
                else if (_draggingExtra is not null && mb.IsReleased() && _hasLeftOriginOnce
                    && (mousePos.Y > _dragStartPos.Y + 24f || mousePos.DistanceTo(_dragStartPos) < PlayEnterDistancePx))
                {
                    _explicitCancel = true;
                    play.CancelPlayCard();
                    vp.SetInputAsHandled();
                    return false;
                }
                else if (!_dragCardPlayable && mb.IsReleased())
                {
                    if (mousePos.DistanceTo(_dragStartPos) >= PlayEnterDistancePx)
                    {
                        // 释放后交由 StartAsync 走原生 CanPlay() 气泡提示并取消。
                        _unplayableReleased = true;
                    }
                    else if (_hasLeftOriginOnce)
                    {
                        _explicitCancel = true;
                        play.CancelPlayCard();
                        vp.SetInputAsHandled();
                        return false;
                    }
                }
            }
        }

        if (inputEvent.IsActionPressed(new StringName("ui_cancel")))
            _explicitCancel = true;

        return true;
    }

    private static void OnCardPlayFinished(Entry entry, bool played)
    {
        try
        {
            HideDropBanner();

            bool wantDropToHand = !played
                && (_dropToHandCommitted || (!_explicitCancel && _hasLeftOriginOnce && IsCurrentMouseInHandDropZone()));
            bool handFullFeedback = _handFullFeedback;

            _activePlay = null;
            _activeEntry = null;
            _hasLeftOriginOnce = false;
            _explicitCancel = false;
            _dropToHandCommitted = false;
            _unplayableReleased = false;
            _handFullFeedback = false;

            if (played)
            {
                var field = _player?.Creature?.GetPower<FusionCultivateFieldPower>();
                if (field is not null && field.Pending.Contains(entry.Planting))
                    MarkPendingPlay(entry.Planting);

                _entries.Remove(entry);
                DisposeEntry(entry);
            }
            else if (wantDropToHand && _player is not null && CultivateSystem.TryEnqueueReadyCardHarvestToHand(_player, entry.Planting))
            {
                MarkPendingPlay(entry.Planting);
                _entries.Remove(entry);
                DisposeEntry(entry);
            }
            else if (GodotObject.IsInstanceValid(entry.Holder))
            {
                entry.Holder.CancelDrag();
                if (_container is not null && GodotObject.IsInstanceValid(_container))
                {
                    _reparenting = true;
                    try
                    {
                        entry.Holder.Reparent(_container, keepGlobalTransform: true);
                    }
                    finally
                    {
                        _reparenting = false;
                    }
                }
                entry.Holder.ZAsRelative = true;
                entry.Holder.ZIndex = 0;
                if (entry.Holder.Hitbox is not null && GodotObject.IsInstanceValid(entry.Holder.Hitbox))
                    entry.Holder.Hitbox.MouseFilter = Control.MouseFilterEnum.Stop;
                entry.Holder.SetClickable(true);

                if (handFullFeedback || wantDropToHand)
                    PlayUnplayableFeedback(entry.Holder);
            }

            Refresh(_player);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ReadyHandUI.OnCardPlayFinished failed: {e}");
        }
    }

    private static void PlayUnplayableFeedback(NHandCardHolder holder)
    {
        try
        {
            holder.Flash();
            var startX = holder.Position.X;
            var tw = holder.CreateTween();
            tw.TweenProperty(holder, "position:x", startX - 6f, 0.04f);
            tw.TweenProperty(holder, "position:x", startX + 6f, 0.05f);
            tw.TweenProperty(holder, "position:x", startX - 4f, 0.04f);
            tw.TweenProperty(holder, "position:x", startX, 0.04f);
        }
        catch
        {
            // Visual feedback only
        }
    }

    public static bool IsMouseInPlayZone(Vector2 mousePos, Vector2 vpSize, bool isLeftMouseDown)
    {
        float dist = mousePos.DistanceTo(_dragStartPos);
        if (dist >= LeaveOriginDistancePx)
            _hasLeftOriginOnce = true;

        if (IsMouseInHandDropZone(mousePos, vpSize) || mousePos.Y < CancelTopEdgePx)
            return false;

        if (_draggingExtra is not null && mousePos.Y > _dragStartPos.Y + 24f)
            return false;

        if (!_dragCardPlayable)
            return _unplayableReleased && dist >= PlayEnterDistancePx;

        return dist >= PlayEnterDistancePx;
    }

    public static bool IsMouseInCancelZone(Vector2 mousePos, Vector2 vpSize)
    {
        float dist = mousePos.DistanceTo(_dragStartPos);
        if (dist >= LeaveOriginDistancePx)
            _hasLeftOriginOnce = true;

        if (IsMouseInHandDropZone(mousePos, vpSize))
            return false;

        if (mousePos.Y < CancelTopEdgePx)
            return _hasLeftOriginOnce;

        return _hasLeftOriginOnce && dist < CancelReturnDistancePx;
    }

    private static void UpdateDropBanner()
    {
        if (_dropBanner is null || !GodotObject.IsInstanceValid(_dropBanner))
            return;

        if (!InCardPlay || _combatUi is null || !GodotObject.IsInstanceValid(_combatUi) || !_combatUi.IsInsideTree())
        {
            _dropBanner.Visible = false;
            return;
        }

        var vp = _combatUi.GetViewport();
        var mousePos = vp.GetMousePosition();
        var vpSize = vp.GetVisibleRect().Size;

        if (!IsMouseInHandDropZone(mousePos, vpSize))
        {
            _dropBanner.Visible = false;
            return;
        }

        bool harvestBlocked = CultivateSystem.IsHarvestBlocked(_player);
        bool handFull = !harvestBlocked && !CanAddToHand();
        bool alert = harvestBlocked || handFull;
        if (_dropBannerLabel is not null && GodotObject.IsInstanceValid(_dropBannerLabel))
        {
            _dropBannerLabel.Text = GetDropBannerText(handFull);
            _dropBannerLabel.AddThemeColorOverride("font_color", alert ? BannerFullBorder : GoldLight);
        }
        if (_dropBannerStyle is not null)
            _dropBannerStyle.BorderColor = alert ? BannerFullBorder : GoldLight;

        _dropBanner.Visible = true;
        var bannerSize = _dropBanner.GetCombinedMinimumSize();
        _dropBanner.Position = new Vector2((vpSize.X - bannerSize.X) * 0.5f, vpSize.Y * 0.68f);
    }

    private static void HideDropBanner()
    {
        if (_dropBanner is not null && GodotObject.IsInstanceValid(_dropBanner))
            _dropBanner.Visible = false;
    }

    private static void HookProcessFrame(SceneTree tree)
    {
        UnhookProcessFrame();
        _tree = tree;
        _tree.ProcessFrame += OnProcessFrame;
        _frameHooked = true;
        _lastRefreshMs = 0;
    }

    private static void UnhookProcessFrame()
    {
        if (!_frameHooked || _tree is null)
            return;

        try
        {
            if (GodotObject.IsInstanceValid(_tree))
                _tree.ProcessFrame -= OnProcessFrame;
        }
        catch
        {
            // SceneTree may be shutting down
        }
        finally
        {
            _tree = null;
            _frameHooked = false;
        }
    }

    private static void OnProcessFrame()
    {
        if (_container is null || !GodotObject.IsInstanceValid(_container))
        {
            UnhookProcessFrame();
            return;
        }

        // 若战斗或玩家回合已结束，主动取消残留的拖拽打出。
        if (InCardPlay && (!CombatManager.Instance.IsInProgress
            || _player?.Creature?.CombatState?.CurrentSide != CombatSide.Player
            || CombatManager.Instance.IsEnemyTurnStarted))
        {
            CancelActivePlay();
            return;
        }

        bool overlayOpen = HasOpenOverlay();
        if (overlayOpen != _lastOverlayOpen)
        {
            _lastOverlayOpen = overlayOpen;
            RefreshLayout();
        }

        UpdateDropBanner();
        float recedeOffset = CultivateFanUI.UpdateRecede(_player, _container.GetViewport());
        if (MathF.Abs(_container.Position.Y - recedeOffset) > 0.01f)
            _container.Position = new Vector2(_container.Position.X, recedeOffset);
        CultivateFanUI.Tick(overlayOpen || InCardPlay || CultivateFanUI.IsReceded);

        if (_entries.Count == 0)
            return;

        ulong nowMs = Time.GetTicksMsec();
        float elapsedSec = nowMs * 0.001f;
        bool doCardRefresh = nowMs - _lastRefreshMs >= RefreshIntervalMs;
        if (doCardRefresh)
            _lastRefreshMs = nowMs;

        for (int i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (!GodotObject.IsInstanceValid(entry.Holder))
                continue;

            float pulse = 0.55f + 0.25f * MathF.Sin(elapsedSec * 2.4f + entry.PhaseOffset);
            if (GodotObject.IsInstanceValid(entry.Glow))
                entry.Glow.Modulate = new Color(1f, 1f, 1f, pulse);

            if (doCardRefresh && !ReferenceEquals(entry, _activeEntry))
                entry.Holder.UpdateCard();
        }
    }

    public static void MarkPendingPlay(Planting planting) => _pendingPlay.Add(planting);

    public static void ReleasePendingPlay(Planting planting) => _pendingPlay.Remove(planting);

    public static void CancelActivePlay()
    {
        try
        {
            HideDropBanner();
            _explicitCancel = true;

            if (_activePlay is not null && GodotObject.IsInstanceValid(_activePlay))
            {
                _activePlay.CancelPlayCard();
                return;
            }

            if (_activeEntry is not null && GodotObject.IsInstanceValid(_activeEntry.Holder))
            {
                var entry = _activeEntry;
                _activeEntry = null;
                entry.Holder.CancelDrag();
                if (_container is not null && GodotObject.IsInstanceValid(_container))
                {
                    _reparenting = true;
                    try
                    {
                        entry.Holder.Reparent(_container, keepGlobalTransform: true);
                    }
                    finally
                    {
                        _reparenting = false;
                    }
                }
                entry.Holder.ZAsRelative = true;
                entry.Holder.ZIndex = 0;
                if (entry.Holder.Hitbox is not null && GodotObject.IsInstanceValid(entry.Holder.Hitbox))
                    entry.Holder.Hitbox.MouseFilter = Control.MouseFilterEnum.Stop;
                entry.Holder.SetClickable(true);
                RefreshLayout();
            }
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] ReadyHandUI.CancelActivePlay failed: {e}");
        }
    }

    public static void Reset()
    {
        try
        {
            UnhookProcessFrame();
            HideDropBanner();

            _explicitCancel = true;
            if (_activePlay is not null && GodotObject.IsInstanceValid(_activePlay))
            {
                _activePlay.CancelPlayCard();
            }
            _activePlay = null;
            _activeEntry = null;

            foreach (var entry in _entries)
                DisposeEntry(entry);
            _entries.Clear();
            foreach (var entry in _growing)
                DisposeEntry(entry);
            _growing.Clear();
            _pendingPlay.Clear();

            if (_previewLayer is not null && GodotObject.IsInstanceValid(_previewLayer))
            {
                _previewLayer.Visible = false;
                _previewLayer.QueueFree();
            }
            _previewLayer = null;
            _lastCombinedCount = -1;

            if (_dropBanner is not null && GodotObject.IsInstanceValid(_dropBanner))
            {
                _dropBanner.Visible = false;
                _dropBanner.QueueFree();
            }

            if (_container is not null && GodotObject.IsInstanceValid(_container))
            {
                _container.Visible = false;
                _container.QueueFree();
            }
        }
        catch
        {
            // UI may already be freed
        }
        finally
        {
            _combatUi = null;
            _container = null;
            _previewLayer = null;
            _lastCombinedCount = -1;
            _draggingExtra = null;
            CultivateFanUI.Reset();
            ReadyExtraHand.Reset();
            _dropBanner = null;
            _dropBannerLabel = null;
            _dropBannerStyle = null;
            _player = null;
            _hasLeftOriginOnce = false;
            _explicitCancel = false;
            _dropToHandCommitted = false;
            _unplayableReleased = false;
            _handFullFeedback = false;
            _reparenting = false;
            _dragCardPlayable = false;
            _lastOverlayOpen = false;
        }
    }
}
